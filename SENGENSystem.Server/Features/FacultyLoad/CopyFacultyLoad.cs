using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.FacultyLoad
{
    public record CopyLoadRequest(Guid? SemesterId);

    /// <summary>
    /// Starts a term's faculty load from the same term of an earlier school year (FR-FAC-06). A class is carried
    /// over to the section with the same program, year level and name, and to the subject with the same code in
    /// that section's own curriculum, so a new catalog or a renamed section never gets a wrong match.
    /// <para>
    /// It only adds. A class somebody already holds this term, a member who is no longer active, and a load that
    /// would pass a member's unit ceiling are left out and listed with the reason, for the Academic Head to settle.
    /// </para>
    /// </summary>
    public static class CopyFacultyLoad
    {
        public static RouteGroupBuilder MapCopyFacultyLoad(this RouteGroupBuilder group)
        {
            group.MapGet("copy", PreviewAsync);
            group.MapPost("copy", ApplyAsync);
            return group;
        }

        private sealed record Copy(FacultyProfile Faculty, Subject Subject, ClassSection Section);

        private sealed record Skipped(string Faculty, string SubjectCode, string ClassSection, string Reason);

        private sealed record Plan(Semester Target, Semester? Source, List<Copy> Copies, List<Skipped> Skipped, int AlreadyThere);

        private static string Name(FacultyProfile faculty) => faculty.User?.FullName ?? "(unknown)";

        // GET /api/faculty-load/copy?semesterId= — what copying would do, before it is done.
        private static async Task<IResult> PreviewAsync(Guid? semesterId, AppDbContext db, CancellationToken ct)
        {
            if (await PlanAsync(semesterId, db, ct) is not { } plan) return NoSemester();
            return Results.Ok(new
            {
                semesterName = plan.Target.Name,
                sourceName = plan.Source?.Name,
                toCopy = plan.Copies.Count,
                alreadyThere = plan.AlreadyThere,
                faculty = plan.Copies.GroupBy(c => c.Faculty.Id).Select(g => new
                {
                    name = Name(g.First().Faculty),
                    classes = g.Count(),
                    units = g.Sum(c => c.Subject.Units)
                }).OrderBy(f => f.name),
                skipped = plan.Skipped
            });
        }

        // POST /api/faculty-load/copy {semesterId}
        private static async Task<IResult> ApplyAsync(CopyLoadRequest request, AppDbContext db, AuditLog audit, Notifier notifier,
            Reports.Live.ReportsBroadcaster broadcaster, CancellationToken ct)
        {
            if (await PlanAsync(request.SemesterId, db, ct) is not { } plan) return NoSemester();
            if (plan.Source is null)
            {
                return Results.Conflict(new { message = $"No earlier school year has a faculty load for the same term as {plan.Target.Name}." });
            }

            foreach (var member in plan.Copies.GroupBy(c => c.Faculty.Id))
            {
                var faculty = member.First().Faculty;
                var units = member.Sum(c => c.Subject.Units);
                db.FacultyLoadAssignments.AddRange(member.Select(c => new FacultyLoadAssignment
                {
                    FacultyProfileId = faculty.Id,
                    SubjectId = c.Subject.Id,
                    ClassSectionId = c.Section.Id,
                    SemesterId = plan.Target.Id
                }));
                notifier.Notify(faculty.UserId, NotificationKind.FacultyLoadUpdated, "Your teaching load was updated",
                    $"{member.Count()} class(es) totaling {units} units were added to your load for {plan.Target.Name}, copied from {plan.Source.Name}.",
                    "/schedule");
                audit.Record(AuditAction.FacultyLoadSaved,
                    $"Copied {member.Count()} classes ({units} units) of {Name(faculty)}'s load from {plan.Source.Name} to {plan.Target.Name}.",
                    "FacultyProfile", faculty.Id.ToString());
            }

            if (plan.Copies.Count > 0)
            {
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    // A class has one teacher: somebody assigned one of these in the meantime.
                    return Results.Conflict(new { message = "The faculty load was being changed at the same time, so nothing was copied. Try again." });
                }
                broadcaster.Announce("faculty-load");
            }
            return Results.Ok(new
            {
                copied = plan.Copies.Count,
                skipped = plan.Skipped,
                message = $"Copied {plan.Copies.Count} class(es) from {plan.Source.Name}."
            });
        }

        private static IResult NoSemester() =>
            Results.BadRequest(new { message = "No semester is available. Create and activate a semester first." });

        private static async Task<Plan?> PlanAsync(Guid? semesterId, AppDbContext db, CancellationToken ct)
        {
            var target = await FacultyLoadEndpoints.ResolveSemesterAsync(semesterId, db, ct);
            if (target is null) return null;

            // The latest earlier semester of the same term that has a load: usually last year's.
            var source = await db.Semesters.AsNoTracking()
                .Where(s => s.Id != target.Id && s.Term == target.Term && s.StartDate < target.StartDate
                    && s.SchoolYearId != target.SchoolYearId
                    && db.FacultyLoadAssignments.Any(l => l.SemesterId == s.Id))
                .OrderByDescending(s => s.StartDate)
                .FirstOrDefaultAsync(ct);
            if (source is null) return new Plan(target, null, [], [], 0);

            var faculty = await db.FacultyProfiles.AsNoTracking().Include(f => f.User).ToDictionaryAsync(f => f.Id, ct);
            var old = await db.FacultyLoadAssignments.AsNoTracking()
                .Include(l => l.Subject).Include(l => l.ClassSection)
                .Where(l => l.SemesterId == source.Id).ToListAsync(ct);
            var sections = (await db.ClassSections.AsNoTracking().Where(c => c.SemesterId == target.Id).ToListAsync(ct))
                .GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
            var subjects = await db.Subjects.AsNoTracking().ToListAsync(ct);
            var offered = sections.Values.ToDictionary(c => c.Id, c => FacultyLoadEndpoints.Offered(c, subjects).ToList());

            var current = await db.FacultyLoadAssignments.AsNoTracking()
                .Where(l => l.SemesterId == target.Id)
                .Select(l => new { l.SubjectId, l.ClassSectionId, l.FacultyProfileId, l.Subject!.Units })
                .ToListAsync(ct);
            var holders = current.ToDictionary(l => (l.SubjectId, l.ClassSectionId), l => l.FacultyProfileId);
            var units = current.GroupBy(l => l.FacultyProfileId).ToDictionary(g => g.Key, g => g.Sum(l => l.Units));

            var copies = new List<Copy>();
            var skipped = new List<Skipped>();
            var alreadyThere = 0;
            foreach (var load in old.OrderBy(l => Name(faculty[l.FacultyProfileId])).ThenBy(l => l.Subject!.Code).ThenBy(l => l.ClassSection!.DisplayName))
            {
                var member = faculty[load.FacultyProfileId];
                void Skip(string reason) => skipped.Add(new(Name(member), load.Subject!.Code, load.ClassSection!.DisplayName, reason));

                if (!sections.TryGetValue(Key(load.ClassSection!), out var section))
                {
                    Skip("There is no such class section this term.");
                    continue;
                }
                var subject = offered[section.Id].FirstOrDefault(s => s.Id == load.SubjectId)
                    ?? offered[section.Id].FirstOrDefault(s => string.Equals(s.Code.Trim(), load.Subject!.Code.Trim(), StringComparison.OrdinalIgnoreCase));
                if (subject is null)
                {
                    Skip("The subject is not in this section's curriculum.");
                    continue;
                }
                if (holders.TryGetValue((subject.Id, section.Id), out var holder))
                {
                    if (holder == member.Id) alreadyThere++;
                    else Skip($"Already assigned to {Name(faculty[holder])}.");
                    continue;
                }
                if (member.User?.IsActive != true)
                {
                    Skip("The faculty member's account is no longer active.");
                    continue;
                }
                var total = units.GetValueOrDefault(member.Id) + subject.Units;
                if (total > member.MaxLoadUnits)
                {
                    Skip($"Would bring the load to {total} units, over the {member.MaxLoadUnits}-unit ceiling.");
                    continue;
                }

                units[member.Id] = total;
                holders[(subject.Id, section.Id)] = member.Id;
                copies.Add(new Copy(member, subject, section));
            }
            return new Plan(target, source, copies, skipped, alreadyThere);
        }

        private static (string Program, int Year, string Name) Key(ClassSection section) =>
            (section.ProgramCode.Trim().ToUpperInvariant(), section.YearLevel, section.SectionName.Trim().ToUpperInvariant());
    }
}
