namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// A student moving from one course to another within the school (a shiftee, FR-SIS-22). Kept as
    /// history: the student record holds only the current program, and a student can shift more than once.
    /// </summary>
    public class ProgramShift
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentRegistrationId { get; set; }

        public StudentRegistration? StudentRegistration { get; set; }

        public ProgramTrack FromProgram { get; set; }

        public ProgramTrack ToProgram { get; set; }

        /// <summary>The term the student starts the new course in. Their new curriculum is the one in force then.</summary>
        public Guid SemesterId { get; set; }

        public Semester? Semester { get; set; }

        /// <summary>Why, as the Registrar recorded it (the approved shifting form, say).</summary>
        public string Reason { get; set; } = string.Empty;

        /// <summary>How many subjects of the new curriculum were credited at once from what the student had passed.</summary>
        public int CarriedOver { get; set; }

        /// <summary>
        /// The credits of the evaluation the shift replaced, as text ("CODE from SOURCE"), because its rows
        /// were read against the old curriculum and are replaced by rows for the new one.
        /// </summary>
        public string? PreviousCredits { get; set; }

        public Guid? ShiftedByUserId { get; set; }

        public DateTime ShiftedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
