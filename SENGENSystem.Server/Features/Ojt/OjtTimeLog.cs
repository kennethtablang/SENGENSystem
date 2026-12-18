using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    /// <summary>Keeping time records trustworthy: the history, the undo window and what to look twice at.</summary>
    internal static class OjtTimeLog
    {
        /// <summary>How long a wrong click on Time in or Time out can simply be taken back.</summary>
        public static readonly TimeSpan UndoWindow = TimeSpan.FromMinutes(5);

        /// <summary>A shorter session than this is probably a wrong click.</summary>
        public const int ShortSessionMinutes = 15;

        /// <summary>Timed in for longer than this probably means a forgotten time out. A night shift may
        /// run past midnight for as long as this; its hours belong to the day it started.</summary>
        public const int LongOpenHours = 12;

        /// <summary>No time out, and too late to be a shift still running.</summary>
        public static bool IsMissed(DutyDay day, DtrPunch punch, DateTime nowUtc) =>
            punch.TimeOutUtc is null && day.WorkDate < OjtCommon.Today
            && nowUtc - punch.TimeInUtc > TimeSpan.FromHours(LongOpenHours);

        public static bool IsMissed(DutyDay day) => day.Punches.Any(p => IsMissed(day, p, DateTime.UtcNow));

        /// <summary>
        /// The typed time out in UTC. One that is not after the time in means the next morning, when
        /// that makes a believable night shift; otherwise it is a typing mistake and null.
        /// </summary>
        public static DateTime? TypedTimeOut(DateTime inUtc, DateOnly workDate, TimeOnly outTime)
        {
            var sameDay = InstitutionClock.ToUtc(workDate.ToDateTime(outTime));
            if (sameDay > inUtc) return sameDay;
            var nextDay = sameDay.AddDays(1);
            return nextDay - inUtc <= TimeSpan.FromHours(LongOpenHours) ? nextDay : null;
        }

        /// <summary>Whether a session would run into another one, including a night shift from the day before.</summary>
        public static bool Overlaps(StudentOjt ojt, Guid? exceptPunchId, DateTime inUtc, DateTime? outUtc) =>
            ojt.Placements.SelectMany(p => p.DutyDays).SelectMany(d => d.Punches).Any(p => p.Id != exceptPunchId
                && inUtc < End(p.TimeInUtc, p.TimeOutUtc) && p.TimeInUtc < End(inUtc, outUtc));

        /// <summary>A forgotten time out must not block every later day, so an open session ends at the longest shift.</summary>
        private static DateTime End(DateTime inUtc, DateTime? outUtc) => outUtc ?? inUtc.AddHours(LongOpenHours);

        /// <summary>The ordinary clicks; every other action is a change worth showing the Academic Head.</summary>
        public static readonly DtrLogAction[] Routine = [DtrLogAction.TimedIn, DtrLogAction.TimedOut];

        public static void Record(AppDbContext db, DutyDay day, DtrPunch punch, DtrLogAction action, Guid userId,
            (DateTime? In, DateTime? Out) before, (DateTime? In, DateTime? Out) after, string? reason = null) =>
            db.DtrLogEntries.Add(new DtrLogEntry
            {
                PlacementId = day.PlacementId,
                WorkDate = day.WorkDate,
                PunchId = punch.Id,
                Action = action,
                ByUserId = userId,
                BeforeInUtc = before.In,
                BeforeOutUtc = before.Out,
                AfterInUtc = after.In,
                AfterOutUtc = after.Out,
                Reason = reason
            });

        /// <summary>The click that can still be taken back, if any. Typed or corrected times are not clicks.</summary>
        public static (DutyDay Day, DtrPunch Punch, bool IsTimeOut, DateTime UntilUtc)? Undoable(OjtPlacement? live, DateTime nowUtc)
        {
            // Yesterday's day too: a night shift is timed out after midnight.
            var recent = live?.DutyDays.Where(d => d.WorkDate >= OjtCommon.Today.AddDays(-1))
                .SelectMany(d => d.Punches.Select(p => (Day: d, Punch: p))).ToList() ?? [];

            // Only the very last click: an open time in, otherwise the latest time out.
            var (day, punch) = recent.OrderByDescending(x => x.Punch.TimeOutUtc ?? DateTime.MaxValue).FirstOrDefault();
            if (punch is null || punch.IsManual || day.Status is not (DutyDayStatus.Open or DutyDayStatus.Returned)) return null;
            var until = (punch.TimeOutUtc ?? punch.TimeInUtc) + UndoWindow;
            return until > nowUtc ? (day, punch, punch.TimeOutUtc is not null, until) : null;
        }

        /// <summary>Why a day deserves a second look before it is approved.</summary>
        public static List<string> Alerts(DutyDay day)
        {
            var alerts = new List<string>();
            if (day.Punches.FirstOrDefault(p => p.TimeOutUtc is null) is { } open)
            {
                if (IsMissed(day)) alerts.Add("No time out");
                else if (DateTime.UtcNow - open.TimeInUtc > TimeSpan.FromHours(LongOpenHours)) alerts.Add($"Timed in for over {LongOpenHours} hours");
            }
            if (day.Punches.Any(p => p.TimeOutUtc is { } o && (o - p.TimeInUtc).TotalMinutes < ShortSessionMinutes))
            {
                alerts.Add($"Session under {ShortSessionMinutes} minutes");
            }
            return alerts;
        }

        /// <summary>The day's history, oldest first.</summary>
        public static async Task<List<object>> ForDayAsync(AppDbContext db, DutyDay day, CancellationToken ct) =>
            (await db.DtrLogEntries.AsNoTracking()
                .Where(e => e.PlacementId == day.PlacementId && e.WorkDate == day.WorkDate)
                .OrderBy(e => e.AtUtc).ToListAsync(ct))
            .Select(e => (object)new
            {
                id = e.Id,
                action = e.Action.ToString(),
                atUtc = OjtCommon.Utc(e.AtUtc),
                beforeInUtc = OjtCommon.Utc(e.BeforeInUtc),
                beforeOutUtc = OjtCommon.Utc(e.BeforeOutUtc),
                afterInUtc = OjtCommon.Utc(e.AfterInUtc),
                afterOutUtc = OjtCommon.Utc(e.AfterOutUtc),
                reason = e.Reason
            }).ToList();

        /// <summary>How many times each day's records were undone, typed, corrected or removed.</summary>
        public static async Task<Dictionary<(Guid PlacementId, DateOnly WorkDate), int>> ChangesAsync(
            AppDbContext db, ICollection<Guid> placementIds, DateOnly? date, CancellationToken ct) =>
            (await db.DtrLogEntries.AsNoTracking()
                .Where(e => placementIds.Contains(e.PlacementId) && !Routine.Contains(e.Action) && (date == null || e.WorkDate == date))
                .GroupBy(e => new { e.PlacementId, e.WorkDate })
                .Select(g => new { g.Key.PlacementId, g.Key.WorkDate, Count = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(x => (x.PlacementId, x.WorkDate), x => x.Count);

        public static string Span(DateTime inUtc, DateTime? outUtc) =>
            $"{InstitutionClock.ToLocal(inUtc):h:mm tt}–{(outUtc is { } o ? OutLabel(inUtc, o) : "(open)")}";

        /// <summary>"6:00 AM (next day)": a night shift's time out says so wherever it is printed.</summary>
        public static string OutLabel(DateTime inUtc, DateTime outUtc)
        {
            var (from, to) = (InstitutionClock.ToLocal(inUtc), InstitutionClock.ToLocal(outUtc));
            return to.ToString("h:mm tt") + (to.Date > from.Date ? " (next day)" : string.Empty);
        }
    }
}
