namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// A bug report, suggestion, or general remark sent from inside SEN-GEN by a signed-in user, and
    /// the record of how it was handled. The reporter is thanked when it arrives and told — in the
    /// app and by email — when it is resolved or closed.
    /// </summary>
    public class FeedbackReport
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>
        /// The short code the reporter is given and can quote ("FB-3F9A21C0"). Taken from the id, so
        /// it exists before the row is saved and the thank-you message can carry it.
        /// </summary>
        public string Reference { get; set; } = string.Empty;

        public FeedbackKind Kind { get; set; }

        /// <summary>The reporter's own rating of how badly a bug affects them; null for non-bugs.</summary>
        public FeedbackSeverity? Severity { get; set; }

        public FeedbackStatus Status { get; set; } = FeedbackStatus.New;

        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        /// <summary>The page the reporter was on, or picked, so the admin can go straight to it.</summary>
        public string? PagePath { get; set; }

        /// <summary>Browser and screen details sent by the client, to help reproduce a bug.</summary>
        public string? BrowserInfo { get; set; }

        public Guid ReporterUserId { get; set; }

        public User? Reporter { get; set; }

        // Snapshot of who reported it, so the record still reads if the account later changes.
        public string ReporterName { get; set; } = string.Empty;

        public string ReporterEmail { get; set; } = string.Empty;

        public string ReporterRole { get; set; } = string.Empty;

        /// <summary>The admin's reply, shown to the reporter and included in the outcome email.</summary>
        public string? ResponseToReporter { get; set; }

        /// <summary>Notes kept between admins. Never shown to the reporter.</summary>
        public string? InternalNote { get; set; }

        /// <summary>The admin who last changed the status.</summary>
        public string? HandledBy { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        /// <summary>When it was last marked Resolved or Closed; cleared if it is reopened.</summary>
        public DateTime? ClosedAtUtc { get; set; }

        /// <summary>
        /// Guards the status change: two admins resolving the same report at once must not both
        /// email the reporter.
        /// </summary>
        public byte[] RowVersion { get; set; } = [];

        public FeedbackScreenshot? Screenshot { get; set; }

        public static string ReferenceFor(Guid id) => "FB-" + id.ToString("N")[..8].ToUpperInvariant();
    }
}
