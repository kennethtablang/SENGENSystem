using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Clearance
{
    /// <summary>
    /// A student with an unfinished clearance from an earlier term cannot move to the next one, unless
    /// the Academic Head allows it for that term. This is the one place that says who is blocked; term
    /// activation, pre-authorization and enlistment all ask it.
    /// </summary>
    internal static class ClearanceHolds
    {
        /// <summary>An earlier term's clearance that is not finished. A null status means it was never requested.</summary>
        public sealed record Unfinished(Guid RegistrationId, Guid PeriodId, string Term, DateOnly TermStart, string Type,
            ClearanceStatus? Status, int Signed, int Items, string? NextOffice)
        {
            public string Progress => Status switch
            {
                null => "not requested",
                ClearanceStatus.Requested => "waiting for the Academic Head's approval",
                ClearanceStatus.Declined => "request declined",
                _ => $"{Signed} of {Items} signed{(NextOffice is null ? string.Empty : $", next: {NextOffice}")}"
            };

            public string What => Type == DefaultTypeName ? Term : $"{Type}, {Term}";
        }

        private const string DefaultTypeName = "";

        /// <summary>
        /// The unfinished clearances of terms that started before <paramref name="target"/>, oldest term
        /// first. Counted: one that was requested and not finished, a declined semester clearance, and a
        /// semester clearance never requested by a student who was enrolled in that term. A term that had
        /// no clearance period never counts, so terms from before the school used this block nobody.
        /// </summary>
        public static async Task<List<Unfinished>> FindAsync(AppDbContext db, Semester target, IReadOnlyCollection<Guid>? only, CancellationToken ct)
        {
            var periods = await db.ClearancePeriods.AsNoTracking()
                .Where(p => p.SemesterId != target.Id && p.Semester!.StartDate < target.StartDate)
                .Select(p => new { p.Id, p.SemesterId, p.ClearanceTypeId, p.OpenDate, Term = p.Semester!.Name, Start = p.Semester.StartDate, Type = p.ClearanceType!.Name, p.ClearanceType.IsActive })
                .ToListAsync(ct);
            if (periods.Count == 0) return [];
            var byId = periods.ToDictionary(p => p.Id);
            var ids = byId.Keys.ToList();
            string TypeOf(Guid typeId, string name) => typeId == ClearanceType.DefaultId ? DefaultTypeName : name;

            var clearances = db.Clearances.AsNoTracking().Where(c => ids.Contains(c.PeriodId));
            if (only is not null) clearances = clearances.Where(c => only.Contains(c.StudentRegistrationId));
            var begun = await clearances
                .Where(c => c.Status == ClearanceStatus.Open || c.Status == ClearanceStatus.Requested
                    || (c.Status == ClearanceStatus.Declined && c.Period!.ClearanceTypeId == ClearanceType.DefaultId))
                .Select(c => new
                {
                    c.StudentRegistrationId, c.PeriodId, c.Status,
                    Items = c.Items.Count,
                    Signed = c.Items.Count(i => i.Status == ClearanceItemStatus.Signed || i.Status == ClearanceItemStatus.Waived),
                    Next = c.Items.Where(i => i.Status != ClearanceItemStatus.Signed && i.Status != ClearanceItemStatus.Waived)
                        .OrderBy(i => i.SignOrder).Select(i => i.Office!.Name).FirstOrDefault()
                }).ToListAsync(ct);
            var found = begun.Select(c => new Unfinished(c.StudentRegistrationId, c.PeriodId, byId[c.PeriodId].Term, byId[c.PeriodId].Start,
                TypeOf(byId[c.PeriodId].ClearanceTypeId, byId[c.PeriodId].Type), c.Status, c.Signed, c.Items, c.Next)).ToList();

            // Enrolled in a term with a semester clearance and never requested it. One query for every
            // such term together: asked a term at a time, each enlistment page cost one more query for
            // every term the school had run, and the pages are opened by every student at once.
            var due = periods.Where(p => p.ClearanceTypeId == ClearanceType.DefaultId && p.IsActive && p.OpenDate <= ClearanceCommon.Today).ToList();
            if (due.Count > 0)
            {
                var dueIds = due.Select(p => p.Id).ToList();
                var enrolled = from p in db.ClearancePeriods.AsNoTracking().Where(p => dueIds.Contains(p.Id))
                               from r in db.SlotRequests.AsNoTracking()
                               where r.Status == SlotRequestStatus.Approved && r.Section!.SemesterId == p.SemesterId
                                   && !db.Clearances.Any(c => c.PeriodId == p.Id && c.StudentRegistrationId == r.StudentRegistrationId)
                               select new { PeriodId = p.Id, r.StudentRegistrationId };
                if (only is not null) enrolled = enrolled.Where(x => only.Contains(x.StudentRegistrationId));
                var never = await enrolled.Distinct().ToListAsync(ct);
                foreach (var period in due)
                    found.AddRange(never.Where(x => x.PeriodId == period.Id)
                        .Select(x => new Unfinished(x.StudentRegistrationId, period.Id, period.Term, period.Start, DefaultTypeName, null, 0, 0, null)));
            }
            return found.OrderBy(u => u.TermStart).ThenBy(u => u.Type).ToList();
        }

        /// <summary>
        /// <see cref="FindAsync"/> for one student, asked of the database once per request: My clearance
        /// and the student dashboard each needed it two to four times (the late clearances, which one to
        /// show, and the enrollment block), and My clearance refreshes every 20 seconds.
        /// </summary>
        public static async Task<IReadOnlyList<Unfinished>> ForStudentAsync(AppDbContext db, Semester target, Guid registrationId, CancellationToken ct) =>
            await db.RememberAsync<List<Unfinished>>((nameof(ClearanceHolds), target.Id, registrationId),
                () => FindAsync(db, target, [registrationId], ct));

        /// <summary>Who of these students is blocked from the term, with the reason in words for staff.</summary>
        public static async Task<Dictionary<Guid, string>> BlockedAsync(AppDbContext db, Semester target, IReadOnlyCollection<Guid> registrationIds, CancellationToken ct)
        {
            var found = await FindAsync(db, target, registrationIds, ct);
            if (found.Count == 0) return [];
            var allowed = await db.ClearanceOverrides.AsNoTracking()
                .Where(o => o.SemesterId == target.Id && registrationIds.Contains(o.StudentRegistrationId)).Select(o => o.StudentRegistrationId).ToListAsync(ct);
            return found.Where(u => !allowed.Contains(u.RegistrationId)).GroupBy(u => u.RegistrationId)
                .ToDictionary(g => g.Key, g => $"Clearance not finished for {Describe(g)}. Only the Academic Head can allow this student to enroll before it is.");
        }

        /// <summary>The same for one student, worded to them; null when nothing stands in the way.</summary>
        public static async Task<string?> BlockerForStudentAsync(AppDbContext db, Semester target, Guid registrationId, CancellationToken ct)
        {
            var found = await ForStudentAsync(db, target, registrationId, ct);
            if (found.Count == 0) return null;
            if (await db.ClearanceOverrides.AnyAsync(o => o.SemesterId == target.Id && o.StudentRegistrationId == registrationId, ct)) return null;
            return $"You cannot move to {target.Name} yet: your clearance is not finished for {Describe(found)}. "
                + "Sign in and finish it under My clearance, or see the Academic Head.";
        }

        private static string Describe(IEnumerable<Unfinished> found) => string.Join("; ", found.Select(u => $"{u.What} ({u.Progress})"));
    }
}
