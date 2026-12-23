namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// The Registrar's manual override of the per-student unit limit (FR-ENL-26): this student may
    /// hold up to <see cref="MaxUnits"/> units in this semester instead of the institutional
    /// <see cref="SystemSettings.MaxEnlistmentUnitsPerStudent"/>. One per student per semester;
    /// changing it rewrites the row and removing it deletes the row, and the audit trail keeps
    /// the history either way.
    /// </summary>
    public class UnitOverload
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentRegistrationId { get; set; }
        public StudentRegistration? StudentRegistration { get; set; }

        public Guid SemesterId { get; set; }
        public Semester? Semester { get; set; }

        /// <summary>The student's unit limit for this semester while the overload stands.</summary>
        public int MaxUnits { get; set; }

        /// <summary>Why the Registrar allowed it (graduating, a back subject, and so on).</summary>
        public string Reason { get; set; } = string.Empty;

        public Guid GrantedByUserId { get; set; }
        public string GrantedByName { get; set; } = string.Empty;
        public DateTime GrantedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
