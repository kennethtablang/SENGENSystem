namespace SENGENSystem.Server.Domain
{
    /// <summary>What happened to a time record. Persisted as a string: append, never rename.</summary>
    public enum DtrLogAction
    {
        TimedIn = 0,
        TimedOut = 1,

        /// <summary>Taken back within the undo window (a wrong click).</summary>
        TimeInUndone = 2,
        TimeOutUndone = 3,

        /// <summary>Typed in after the fact (OJT-18).</summary>
        ManualAdded = 4,
        MissingTimeOutAdded = 5,

        /// <summary>The student changed or removed a recorded time, with a reason.</summary>
        Corrected = 6,
        Removed = 7
    }

    /// <summary>
    /// The history of a student's time records. Entries are only ever added, so a corrected, removed
    /// or undone time still shows what was first recorded. It hangs on the placement and the date, not
    /// on the punch or the duty day, because those can be removed and the history must outlive them.
    /// </summary>
    public class DtrLogEntry
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid PlacementId { get; set; }

        public OjtPlacement? Placement { get; set; }

        public DateOnly WorkDate { get; set; }

        /// <summary>The punch concerned; kept for reference only, it may no longer exist.</summary>
        public Guid PunchId { get; set; }

        public DtrLogAction Action { get; set; }

        public DateTime AtUtc { get; set; } = DateTime.UtcNow;

        public DateTime? BeforeInUtc { get; set; }

        public DateTime? BeforeOutUtc { get; set; }

        public DateTime? AfterInUtc { get; set; }

        public DateTime? AfterOutUtc { get; set; }

        public string? Reason { get; set; }

        public Guid ByUserId { get; set; }
    }
}
