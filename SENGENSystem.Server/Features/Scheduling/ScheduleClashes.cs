using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Formatting;
using SENGENSystem.Server.Common.Persistence;

namespace SENGENSystem.Server.Features.Scheduling
{
    /// <summary>
    /// The hard constraints (FR-SCHED-02) checked over a term's whole saved timetable, not one placement
    /// at a time: a room, a teacher or a student block in two classes at once.
    ///
    /// <para>
    /// The generator and the board each refuse a clash when they place a class, but a clash can still be
    /// saved: one left by an earlier version of the system, two people placing classes at the same
    /// moment, or a row written outside the system. Finalize and publish ask this before they sign a
    /// timetable off (FR-PUB-01, "constraint-verified"), so a double-booking never reaches students as
    /// official. Only clashes that involve a draft row count: a clash between two classes already
    /// published is fixed on the board as an amendment, and does not hold back the rest of the draft.
    /// </para>
    /// </summary>
    public static class ScheduleClashes
    {
        /// <summary>Plain sentences, one per clash, in timetable order; empty when the timetable is clean.</summary>
        public static async Task<List<string>> InDraftAsync(AppDbContext db, Guid semesterId, CancellationToken ct)
        {
            var rows = await db.ScheduleAssignments.AsNoTracking()
                .Where(a => a.SemesterId == semesterId)
                .Select(a => new Row(
                    a.IsPublished,
                    (int)a.TimeSlot!.Day, a.TimeSlot.StartMinutes, a.TimeSlot.EndMinutes,
                    a.RoomId, a.Room!.Name,
                    a.FacultyProfileId, a.FacultyProfile!.User!.FirstName + " " + a.FacultyProfile.User.LastName,
                    a.Section!.ProgramCode + " " + a.Section.YearLevel + "-" + a.Section.Block,
                    a.Section.Subject!.Code))
                .ToListAsync(ct);

            var found = new List<(int Day, int Start, string Text)>();
            foreach (var day in rows.GroupBy(r => r.Day))
            {
                var list = day.OrderBy(r => r.Start).ThenBy(r => r.End).ToList();
                for (var i = 0; i < list.Count; i++)
                {
                    for (var j = i + 1; j < list.Count && list[j].Start < list[i].End; j++)
                    {
                        var (a, b) = (list[i], list[j]);
                        if (a.IsPublished && b.IsPublished) continue;
                        var when = $"{(DayOfWeek)a.Day} {ClockText.Hhmm(Math.Max(a.Start, b.Start))}–{ClockText.Hhmm(Math.Min(a.End, b.End))}";
                        var both = $"{a.Cohort} {a.Subject} and {b.Cohort} {b.Subject}";
                        if (a.RoomId == b.RoomId)
                            found.Add((a.Day, a.Start, $"{a.Room} is booked twice on {when}: {both}."));
                        if (a.FacultyId == b.FacultyId)
                            found.Add((a.Day, a.Start, $"{a.Faculty} teaches two classes on {when}: {both}."));
                        if (a.Cohort == b.Cohort)
                            found.Add((a.Day, a.Start, $"{a.Cohort} has two classes on {when}: {a.Subject} and {b.Subject}."));
                    }
                }
            }
            // Monday first, as the week is read (DayOfWeek counts Sunday as 0).
            return found.OrderBy(f => (f.Day + 6) % 7).ThenBy(f => f.Start).Select(f => f.Text).ToList();
        }

        /// <summary>The refusal finalize and publish give, naming the first few clashes; null when there are none.</summary>
        public static string? Refusal(IReadOnlyList<string> clashes, string action)
        {
            if (clashes.Count == 0) return null;
            var shown = string.Join(" ", clashes.Take(3));
            var more = clashes.Count > 3 ? $" And {clashes.Count - 3} more." : string.Empty;
            return $"The timetable has {clashes.Count} clash(es) to fix on the board before you {action}: {shown}{more}";
        }

        private sealed record Row(
            bool IsPublished, int Day, int Start, int End,
            Guid RoomId, string Room, Guid FacultyId, string Faculty, string Cohort, string Subject);
    }
}
