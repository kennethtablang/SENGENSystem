using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    public record DutyHourRequest(string? Day, string? Start, string? End);

    public record DutyScheduleRequest(List<DutyHourRequest>? Days);

    /// <summary>
    /// The weekly duty schedule of a placement, and where it overlaps the student's classes (INT-03).
    /// An overlap is a warning, never a refusal: a school and an agency can agree to one, and the
    /// people deciding only need to see it. The OJT subject's own class is never an overlap.
    /// </summary>
    internal static class OjtDutySchedule
    {
        /// <summary>Monday first, as the pages list it.</summary>
        private static int Order(DayOfWeek day) => ((int)day + 6) % 7;

        public static IEnumerable<OjtDutyHour> Sorted(IEnumerable<OjtDutyHour> hours) => hours.OrderBy(h => Order(h.Day));

        public static List<object> Dto(OjtPlacement p) => Sorted(p.DutyHours).Select(h => (object)new
        {
            day = h.Day.ToString(),
            start = Clock(h.StartMinutes, "HH:mm"),
            end = Clock(h.EndMinutes, "HH:mm")
        }).ToList();

        private static string Clock(int minutes, string format) =>
            new TimeOnly(minutes / 60, minutes % 60).ToString(format, CultureInfo.InvariantCulture);

        private static string Range(int start, int end) => $"{Clock(start, "h:mm tt")}–{Clock(end, "h:mm tt")}";

        /// <summary>"Monday 10:00 PM–6:00 AM (next day)"</summary>
        private static string Label(OjtDutyHour h) =>
            $"{h.Day} {Range(h.StartMinutes, h.EndMinutes)}{(h.EndsNextDay ? " (next day)" : string.Empty)}";

        /// <summary>Reads a typed schedule. An empty one is allowed: duty with no fixed hours.</summary>
        public static (List<OjtDutyHour> Hours, string? Error) Parse(DutyScheduleRequest request)
        {
            var hours = new List<OjtDutyHour>();
            foreach (var row in request.Days ?? [])
            {
                if (!Enum.TryParse<DayOfWeek>(row.Day, true, out var day) || !Enum.IsDefined(day)) return ([], "Choose the duty days.");
                if (hours.Any(h => h.Day == day)) return ([], $"{day} is listed twice.");
                if (!TryMinutes(row.Start, out var start) || !TryMinutes(row.End, out var end)) return ([], $"Enter the start and end time for {day}.");
                var hour = new OjtDutyHour { Day = day, StartMinutes = start, EndMinutes = end };
                if (hour.LengthMinutes > OjtTimeLog.LongOpenHours * 60)
                {
                    return ([], $"{day}: a duty can be at most {OjtTimeLog.LongOpenHours} hours. Check the end time.");
                }
                hours.Add(hour);
            }
            return (hours, null);
        }

        private static bool TryMinutes(string? value, out int minutes)
        {
            var ok = TimeOnly.TryParseExact((value ?? string.Empty).Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
            minutes = time.Hour * 60 + time.Minute;
            return ok;
        }

        /// <summary>Puts the new schedule in place of the old one. Returns its wording for the audit log.</summary>
        public static async Task<(string Before, string After)> ReplaceAsync(AppDbContext db, OjtPlacement placement, List<OjtDutyHour> hours, CancellationToken ct)
        {
            static string Describe(IEnumerable<OjtDutyHour> list) =>
                string.Join(", ", Sorted(list).Select(Label)) is { Length: > 0 } text ? text : "no fixed hours";

            var old = await db.OjtDutyHours.Where(h => h.PlacementId == placement.Id).ToListAsync(ct);
            var before = Describe(old);
            db.OjtDutyHours.RemoveRange(old);
            foreach (var hour in hours) hour.PlacementId = placement.Id;
            db.OjtDutyHours.AddRange(hours);
            return (before, Describe(hours));
        }

        /// <summary>The duty schedule of each student who is at an agency, including one carried over from an earlier term.</summary>
        public static async Task<ILookup<Guid, OjtDutyHour>> ForStudentsAsync(
            AppDbContext db, IReadOnlyCollection<Guid> registrationIds, Guid semesterId, CancellationToken ct) =>
            (await db.OjtDutyHours.AsNoTracking()
                .Where(h => (h.Placement!.Status == PlacementStatus.Preparing || h.Placement.Status == PlacementStatus.Ready)
                    && (h.Placement.StudentOjt!.SemesterId == semesterId || h.Placement.StudentOjt.Status != OjtStatus.Completed)
                    && registrationIds.Contains(h.Placement.StudentOjt.StudentRegistrationId))
                .Select(h => new { h.Placement!.StudentOjt!.StudentRegistrationId, Hour = h })
                .ToListAsync(ct))
            .ToLookup(x => x.StudentRegistrationId, x => x.Hour);

        /// <summary>Each class meeting that falls in the duty hours, in words; empty when none does.</summary>
        public static List<string> Overlaps(IEnumerable<OjtDutyHour> duty, IEnumerable<TimeSlot> meetings)
        {
            var hours = duty.ToList();
            return meetings.OrderBy(m => Order(m.Day)).ThenBy(m => m.StartMinutes)
                .Select(m => (Meeting: m, Duty: hours.FirstOrDefault(h => h.OverlapsWith(m))))
                .Where(x => x.Duty is not null)
                .Select(x => $"{x.Meeting.Day} {Range(x.Meeting.StartMinutes, x.Meeting.EndMinutes)}, during duty on {Label(x.Duty!)}")
                .ToList();
        }

        /// <summary>Which of each student's requested or approved classes this term overlap their duty.</summary>
        public static async Task<Dictionary<Guid, List<string>>> ClassOverlapsAsync(
            AppDbContext db, IReadOnlyCollection<Guid> registrationIds, Guid semesterId, CancellationToken ct)
        {
            var duty = await ForStudentsAsync(db, registrationIds, semesterId, ct);
            if (duty.Count == 0) return [];

            var withDuty = duty.Select(d => d.Key).ToList();
            var seats = await db.SlotRequests.AsNoTracking()
                .Where(r => withDuty.Contains(r.StudentRegistrationId) && r.Section!.SemesterId == semesterId && !r.Section.Subject!.IsInternship
                    && (r.Status == SlotRequestStatus.Requested || r.Status == SlotRequestStatus.Approved))
                .Select(r => new { r.StudentRegistrationId, r.SectionId, r.Section!.Subject!.Code })
                .ToListAsync(ct);
            var meetings = await MeetingsAsync(db, seats.Select(s => s.SectionId).Distinct().ToList(), ct);

            return seats
                .SelectMany(s => Overlaps(duty[s.StudentRegistrationId], meetings[s.SectionId]).Select(text => (s.StudentRegistrationId, Text: $"{s.Code} {text}")))
                .GroupBy(x => x.StudentRegistrationId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Text).ToList());
        }

        /// <summary>The published meeting times of these sections.</summary>
        public static async Task<ILookup<Guid, TimeSlot>> MeetingsAsync(AppDbContext db, IReadOnlyCollection<Guid> sectionIds, CancellationToken ct) =>
            (await db.ScheduleAssignments.AsNoTracking()
                .Where(a => sectionIds.Contains(a.SectionId) && a.IsPublished)
                .Select(a => new { a.SectionId, a.TimeSlot })
                .ToListAsync(ct))
            .Where(a => a.TimeSlot is not null)
            .ToLookup(a => a.SectionId, a => a.TimeSlot!);

        /// <summary>"Duty schedule saved." plus what it overlaps, for the person who saved it.</summary>
        public static object Saved(IReadOnlyCollection<string>? overlaps) => new
        {
            message = overlaps is { Count: > 0 }
                ? $"Duty schedule saved. It overlaps {overlaps.Count} class meeting{(overlaps.Count == 1 ? string.Empty : "s")}."
                : "Duty schedule saved.",
            overlaps = overlaps ?? []
        };
    }
}
