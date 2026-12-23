namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// Institution-wide scheduling parameters the School Admin can tune (FR-SCHED-05).
    /// A single row: <see cref="SingletonId"/> keys it so the table can never grow a second
    /// competing configuration. Values that belong to an individual record stay on that record
    /// — per-faculty ceilings live on <see cref="FacultyProfile.MaxLoadUnits"/> and a section's
    /// own seat count on <see cref="Section.Capacity"/>; only the institutional defaults and
    /// ceilings live here.
    /// </summary>
    public class SystemSettings
    {
        /// <summary>The only valid primary key — there is exactly one settings row.</summary>
        public const int SingletonId = 1;

        public int Id { get; set; } = SingletonId;

        /// <summary>
        /// The institutional ceiling on a section's seat count (FR-ENL-03). New sections are
        /// created at this value and no section may be set above it. Lowering it never rewrites
        /// existing sections: a section whose seats are already taken must keep them, since
        /// dropping <see cref="Section.Capacity"/> below its EnrolledCount would violate the
        /// CK_Sections_EnrolledCount database constraint. Sections above a lowered cap are
        /// reported to the admin rather than silently changed.
        /// </summary>
        public int SectionCapacityCap { get; set; } = Section.DefaultCapacityCap;

        // ---- Soft-constraint weights the CSP engine optimises against (FR-SCHED-03/-05) ----
        // Relative importance of each soft constraint; the engine normalises every term to 0..1
        // before weighting, so these numbers mean what they appear to mean. The defaults mirror
        // the engine's built-in SoftWeights so a fresh database behaves exactly as before this
        // became tunable. The Academic Head adjusts them before regenerating a timetable.

        /// <summary>How much honouring a faculty member's preferred teaching window matters (S1).</summary>
        public double WeightPreference { get; set; } = 0.40;

        /// <summary>How much minimising idle gaps between classes matters (S2).</summary>
        public double WeightIdleGap { get; set; } = 0.35;

        /// <summary>How much snugly fitting a section into a right-sized room matters.</summary>
        public double WeightRoomFit { get; set; } = 0.25;

        /// <summary>The longest idle gap the engine treats as "as bad as it gets", in hours.</summary>
        public double GapSaturationHours { get; set; } = 8.0;

        // ---- Enrollment / enlistment governance (FR-ENL) ----

        /// <summary>
        /// Institution-wide switch for online slot selection (FR-ENL). When false, students cannot
        /// file new slot requests regardless of their individual eligibility — the Registrar closes
        /// enlistment between periods without deactivating anyone.
        /// </summary>
        public bool EnlistmentOpen { get; set; } = true;

        /// <summary>
        /// Institution-wide switch for returning-student term activation. When false the public
        /// self-service lookup and request are both refused, so the school closes activation
        /// between terms without touching any individual record. Mirrors
        /// <see cref="EnlistmentOpen"/>, and is opened/closed by the same people who govern the
        /// enrollment cycle — the Registrar and Academic Head as well as the two admin roles.
        /// </summary>
        public bool TermActivationOpen { get; set; } = true;

        /// <summary>The unit limit a new installation starts with (FR-ENL-09).</summary>
        public const int DefaultMaxEnlistmentUnits = 25;

        /// <summary>
        /// The most subject units a single student may hold across their requested/approved sections
        /// in a term (FR-ENL-09), 25 by default. 0 means no institutional ceiling — only per-section
        /// capacity applies. The Registrar can let one student go over it for a term with a
        /// <see cref="UnitOverload"/>.
        /// </summary>
        public int MaxEnlistmentUnitsPerStudent { get; set; } = DefaultMaxEnlistmentUnits;

        /// <summary>
        /// The smallest enrollment a section should reach to be viable to run. Advisory: sections
        /// below it are surfaced to the admin (like sections above the seat cap) rather than blocked.
        /// </summary>
        public int MinSectionEnrollment { get; set; } = 15;

        /// <summary>
        /// Approve a seat request at once when it passes every check, so the Registrar's queue holds
        /// only the ones that need a person (see <c>RequestSlotEndpoint</c>). Off by default.
        /// </summary>
        public bool AutoApproveSeats { get; set; }

        /// <summary>
        /// Clear a student for enlistment as soon as the SIS is confirmed and the papers required for
        /// authorization are on file (FR-PRE-02). Revoking stays manual. Off by default.
        /// </summary>
        public bool AutoPreAuthorize { get; set; }

        /// <summary>
        /// Let the Registrar close a term: every approved subject with no result is recorded as Passed in one
        /// step, and only the failures and drops are typed (FR-ENL-23). Off by default, so every result is
        /// recorded by hand.
        /// </summary>
        public bool CloseTermEnabled { get; set; }

        /// <summary>
        /// Shows Owlie AI, the help assistant, to everyone signed in (FR-HELP-01). Off by default: each question
        /// is sent to an outside AI service, so the Super Admin turns it on from Settings once the school has
        /// agreed to that and the server has a key.
        /// </summary>
        public bool OwlieEnabled { get; set; }

        // ---- Scheduling engine budgets (FR-SCHED-07) ----

        /// <summary>Wall-clock ceiling for one CSP generation run, in seconds (the engine's safety budget).</summary>
        public int ScheduleTimeBudgetSeconds { get; set; } = 20;

        /// <summary>Search-step ceiling for one CSP generation run, in thousands of steps.</summary>
        public int ScheduleMaxStepsThousands { get; set; } = 2000;

        /// <summary>
        /// The earliest a generated class may start, in minutes from midnight (FR-SCHED-05). The
        /// engine only builds its blocks from allowable periods at or after this time, so the
        /// institution decides when the teaching day opens without editing the period grid — a
        /// 07:30 start simply drops the 07:00 period from consideration. Manual board placements
        /// are unaffected; this governs generation.
        /// </summary>
        public int ClassDayStartMinutes { get; set; } = 7 * 60;

        /// <summary>
        /// How much one contact hour of laboratory counts toward a faculty member's teaching hours
        /// on the faculty-loading memo (STI credits laboratory below lecture, so Teaching hrs can
        /// be less than Contact hrs). 1.0 — the default — credits laboratory hour for hour, which
        /// is what the memo printed before this was configurable. Lecture is always 1.0.
        /// </summary>
        public double LabTeachingCreditFactor { get; set; } = DefaultLabTeachingCreditFactor;

        public const double DefaultLabTeachingCreditFactor = 1.0;
        public const double MinLabTeachingCreditFactor = 0.25;
        public const double MaxLabTeachingCreditFactor = 1.0;

        // ---- Idle sign-out (OJT and clearance spec, NFR-09) ----

        /// <summary>Minutes without activity before staff are signed out. 0, the default, never does.</summary>
        public int StaffIdleMinutes { get; set; }

        /// <summary>The same for students, who mostly use their own phones.</summary>
        public int StudentIdleMinutes { get; set; }

        public const int MinIdleMinutes = 5;
        public const int MaxIdleMinutes = 480;

        // ---- Backup of uploaded files ----

        /// <summary>How often the system gathers finished files into a backup for the Academic Head to download.</summary>
        public FileBackupFrequency BackupFrequency { get; set; } = FileBackupFrequency.Weekly;

        /// <summary>Days after the download until the files are removed from the system. 0 = never removed automatically.</summary>
        public int BackupRemoveAfterDays { get; set; } = 7;

        /// <summary>Off by default: inside a ZIP a medical certificate is no longer encrypted.</summary>
        public bool BackupMedicalCertificates { get; set; }

        public bool BackupClearanceProofs { get; set; } = true;

        public DateOnly? BackupLastRunOn { get; set; }

        public const int MaxBackupRemoveAfterDays = 90;

        // ---- Institution identity ----

        /// <summary>
        /// The institution/branch name printed on official documents — the faculty-loading
        /// confirmation memo, the prospectus, the evaluation sheet, and the registration form.
        /// Configurable rather than hardcoded so a branch other than the one SEN-GEN was built for
        /// prints its own name. Documents print it in capitals; store it in the form people write it.
        /// </summary>
        public string InstitutionName { get; set; } = DefaultInstitutionName;

        public const string DefaultInstitutionName = "STI College Alaminos";
        public const int InstitutionNameMaxLength = 120;

        /// <summary>Audit breadcrumb: when the parameters were last touched, and by whom.</summary>
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public Guid? UpdatedByUserId { get; set; }
    }
}
