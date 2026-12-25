namespace SENGENSystem.Server.Domain
{
    /// <summary>A quick note for one box of OJT monitoring, shared by the Academic Head and the OJT Coordinators.</summary>
    public class OjtNoteTemplate
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>The box it fills, one of <c>OjtQuickNotes.Uses</c>.</summary>
        public string Use { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;

        public Guid CreatedByUserId { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>A faculty member the Academic Head put in charge of one program's OJT students. One row per program.</summary>
    public class OjtCoordinator
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>The faculty member.</summary>
        public Guid UserId { get; set; }

        public User? User { get; set; }

        public ProgramTrack Program { get; set; }

        public Guid AssignedByUserId { get; set; }

        public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// The required OJT hours for one program in one term (OJT-01/02, BR-O1). Never fixed in code:
    /// a program without a row cannot start OJT (OJT-03).
    /// </summary>
    public class OjtRequirement
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public ProgramTrack Program { get; set; }

        public Guid SemesterId { get; set; }

        public Semester? Semester { get; set; }

        public int RequiredHours { get; set; }

        /// <summary>The most hours that count toward the total on one duty day (OJT-02, OJT-20).</summary>
        public int MaxHoursPerDay { get; set; } = 8;

        public Guid SetByUserId { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// The school's own wording for a generated OJT document (OJT-11: the MOA "from the school's
    /// template"). One row per <see cref="Kind"/>; no row means the built-in wording is used. Text
    /// with <c>{Placeholders}</c> filled in at generation, see <c>MoaTemplate</c>.
    /// </summary>
    public class OjtTemplate
    {
        public const int MaxTextLength = 20000;

        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>Which document: <c>Moa</c>.</summary>
        public string Kind { get; set; } = string.Empty;

        public string Text { get; set; } = string.Empty;

        public Guid UpdatedByUserId { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// The school's names and contacts printed on the OJT papers (MOA, endorsement letter). One row;
    /// none yet means these defaults. A blank name prints as a line to fill in by hand.
    /// </summary>
    public class OjtPaperDetails
    {
        public const int SingletonId = 1;

        public int Id { get; set; } = SingletonId;

        public string SchoolAddress { get; set; } = "08 Marcos Ave., Alaminos City, Pangasinan";

        /// <summary>Where agreements are signed, as the MOA states it.</summary>
        public string SigningPlace { get; set; } = "Alaminos City, Pangasinan";

        public string SchoolAdministrator { get; set; } = string.Empty;

        public string AcademicHead { get; set; } = string.Empty;

        public string ProgramHeadItp { get; set; } = string.Empty;

        public string ProgramHeadHrs { get; set; } = string.Empty;

        public string ProgramHeadHra { get; set; } = string.Empty;

        /// <summary>The number and email the endorsement letter tells the company to contact.</summary>
        public string ContactNumber { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        /// <summary>Letters are printed on STI letterhead paper, so their top is left empty.</summary>
        public bool UsesLetterheadPaper { get; set; }

        public Guid? UpdatedByUserId { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public string ProgramHead(ProgramTrack program) => program switch
        {
            ProgramTrack.ITP => ProgramHeadItp,
            ProgramTrack.HRS => ProgramHeadHrs,
            ProgramTrack.HRA => ProgramHeadHra,
            _ => string.Empty
        };
    }

    /// <summary>
    /// One student's OJT for one term. Holds the required hours once; each agency is an
    /// <see cref="OjtPlacement"/> under it, and remaining hours are always computed across all of
    /// them — never stored — so a transfer cannot leave them out of step (OJT-38).
    /// </summary>
    public class StudentOjt
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentRegistrationId { get; set; }

        public StudentRegistration? StudentRegistration { get; set; }

        public Guid SemesterId { get; set; }

        public Semester? Semester { get; set; }

        /// <summary>Copied from the program's <see cref="OjtRequirement"/>; 0 until one is set.</summary>
        public int RequiredHours { get; set; }

        public OjtStatus Status { get; set; } = OjtStatus.NotStarted;

        public DateTime? CompletedAtUtc { get; set; }

        public Guid? CompletedByUserId { get; set; }

        /// <summary>The internship grade the Academic Head confirms on completion (INT-04).</summary>
        public string? FinalGrade { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<OjtPlacement> Placements { get; set; } = new List<OjtPlacement>();
    }

    /// <summary>A host training establishment (HTE). It has no login; it is kept as a record only.</summary>
    public class HostEstablishment
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public string HeadName { get; set; } = string.Empty;

        public string HeadTitle { get; set; } = string.Empty;

        public string ContactNo { get; set; } = string.Empty;

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// One agency a student is placed at. Carries the establishment review, the MOA (with its own
    /// copy of the establishment details, so a signed agreement never changes when the HTE record
    /// does), the ready/start step, and — if it ends early — the termination.
    /// </summary>
    public class OjtPlacement
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentOjtId { get; set; }

        public StudentOjt? StudentOjt { get; set; }

        /// <summary>1 for the first agency, 2 after a termination, and so on.</summary>
        public int PlacementNo { get; set; } = 1;

        public Guid HostEstablishmentId { get; set; }

        public HostEstablishment? HostEstablishment { get; set; }

        /// <summary>The agency's coordinator, as the pages and forms call them. Optional, like the contact.</summary>
        public string SupervisorName { get; set; } = string.Empty;

        public string SupervisorContact { get; set; } = string.Empty;

        // The agency's head and contact as THIS student entered them. They live on the placement, not
        // on the shared HostEstablishment row, so one student's entry can never change what another
        // student at the same agency sees or what their MOA says. The shared row takes them only
        // when the Academic Head confirms (DecideEstablishment).
        public string HteHeadName { get; set; } = string.Empty;

        public string HteHeadTitle { get; set; } = string.Empty;

        public string HteContactNo { get; set; } = string.Empty;

        // ---- Establishment review (OJT-09/10) ----
        public EstablishmentReview EstablishmentStatus { get; set; } = EstablishmentReview.Draft;

        public string? EstablishmentRemarks { get; set; }

        public DateTime? EstablishmentSubmittedAtUtc { get; set; }

        // ---- Start (OJT-15/16) ----
        public PlacementStatus Status { get; set; } = PlacementStatus.Preparing;

        public Guid? MarkedReadyByUserId { get; set; }

        public DateTime? MarkedReadyAtUtc { get; set; }

        public DateOnly? StartDate { get; set; }

        public DateOnly? EndDate { get; set; }

        // ---- MOA (OJT-11/12/13, BR-O4/O7) ----
        public MoaStatus MoaStatus { get; set; } = MoaStatus.None;

        public string? MoaNo { get; set; }

        public string? MoaHteName { get; set; }

        public string? MoaHteAddress { get; set; }

        public string? MoaHeadName { get; set; }

        public string? MoaHeadTitle { get; set; }

        // The school's side as it stood when this MOA was generated, so a new administrator or
        // Academic Head never changes one already issued. Blank prints a line to fill in by hand.
        public string? MoaSchoolAddress { get; set; }

        public string? MoaSigningPlace { get; set; }

        public string? MoaSchoolAdministrator { get; set; }

        public string? MoaAcademicHead { get; set; }

        /// <summary>
        /// The MOA wording in force when this MOA was generated, so a later edit of the school's
        /// template never changes an MOA already issued. Null for MOAs generated before templates
        /// existed: those use the built-in wording.
        /// </summary>
        public string? MoaTemplateText { get; set; }

        public Guid? MoaGeneratedByUserId { get; set; }

        public DateTime? MoaGeneratedAtUtc { get; set; }

        public DateTime? MoaReleasedAtUtc { get; set; }

        public DateOnly? MoaSignedOn { get; set; }

        public Guid? MoaSignedFileId { get; set; }

        /// <summary>The agency uses its own MOA: there is no school MOA number or PDF, only the uploaded scan.</summary>
        public bool MoaFromAgency { get; set; }

        /// <summary>The agency's terms the school read, before anyone signed.</summary>
        public Guid? MoaTermsFileId { get; set; }

        public DateTime? MoaTermsAcceptedAtUtc { get; set; }

        public Guid? MoaTermsAcceptedByUserId { get; set; }

        public string? MoaTermsAcceptedByName { get; set; }

        /// <summary>Why the Academic Head returned the agency's terms or MOA the student uploaded.</summary>
        public string? MoaRemarks { get; set; }

        // ---- Termination (OJT-35/36/37, BR-O13..O15) ----
        public string? TerminationRequestReason { get; set; }

        public DateTime? TerminationRequestedAtUtc { get; set; }

        public string? TerminationRequestRemarks { get; set; }

        public TerminationReason? TerminationReason { get; set; }

        public string? TerminationDetails { get; set; }

        public DateOnly? LastDutyDate { get; set; }

        public Guid? TerminatedByUserId { get; set; }

        public DateTime? TerminatedAtUtc { get; set; }

        public Guid? TerminationFileId { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<DutyDay> DutyDays { get; set; } = new List<DutyDay>();

        /// <summary>The agreed weekly duty schedule (INT-03); empty when there are no fixed hours.</summary>
        public ICollection<OjtDutyHour> DutyHours { get; set; } = new List<OjtDutyHour>();

        public ICollection<OjtDocument> Documents { get; set; } = new List<OjtDocument>();

        /// <summary>The placement still in play — not ended by termination or completion.</summary>
        public bool IsLive => Status is PlacementStatus.Preparing or PlacementStatus.Ready;
    }

    /// <summary>A file the student or the Academic Head attached to a placement (OJT-13/14/22/31).</summary>
    public class OjtDocument
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid PlacementId { get; set; }

        public OjtPlacement? Placement { get; set; }

        public OjtDocumentType Type { get; set; }

        /// <summary>For a signed DTR photo: the month it covers, "yyyy-MM".</summary>
        public string? CoverMonth { get; set; }

        public Guid FileId { get; set; }

        public Guid UploadedByUserId { get; set; }

        public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;

        public string? Remarks { get; set; }
    }

    /// <summary>
    /// One duty day: its time punches (the digital DTR), its journal entry, and the Academic Head's
    /// review. A day counts only once approved (BR-O8), and the minutes it counts for are frozen at
    /// approval so a later change to the daily cap does not rewrite history.
    /// </summary>
    public class DutyDay
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid PlacementId { get; set; }

        public OjtPlacement? Placement { get; set; }

        public DateOnly WorkDate { get; set; }

        public DutyDayStatus Status { get; set; } = DutyDayStatus.Open;

        public DateTime? SubmittedAtUtc { get; set; }

        /// <summary>Minutes credited on approval (capped at the daily limit). 0 until approved.</summary>
        public int ApprovedMinutes { get; set; }

        public Guid? ReviewedByUserId { get; set; }

        public DateTime? ReviewedAtUtc { get; set; }

        public string? Remarks { get; set; }

        // ---- Daily journal (OJT-23/25) ----
        public string? Activities { get; set; }

        public string? Reflection { get; set; }

        public DateTime? JournalUpdatedAtUtc { get; set; }

        public ICollection<DtrPunch> Punches { get; set; } = new List<DtrPunch>();

        public ICollection<JournalImage> Images { get; set; } = new List<JournalImage>();
    }

    /// <summary>One time-in/time-out pair; several a day cover breaks and split shifts (OJT-17).</summary>
    public class DtrPunch
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid DutyDayId { get; set; }

        public DutyDay? DutyDay { get; set; }

        public DateTime TimeInUtc { get; set; }

        public DateTime? TimeOutUtc { get; set; }

        /// <summary>Typed in after the fact rather than punched on the server clock (OJT-18).</summary>
        public bool IsManual { get; set; }

        public string? ManualReason { get; set; }
    }

    /// <summary>A captioned photo on a journal entry, visible only to the student and the Academic Head (BR-O11).</summary>
    public class JournalImage
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid DutyDayId { get; set; }

        public DutyDay? DutyDay { get; set; }

        public Guid FileId { get; set; }

        public string Caption { get; set; } = string.Empty;

        public int SortOrder { get; set; }
    }

    /// <summary>The student's resume details (OJT-06/07/08). Name, program and contact come from the SIS.</summary>
    public class ResumeProfile
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentRegistrationId { get; set; }

        public StudentRegistration? StudentRegistration { get; set; }

        public string Objective { get; set; } = string.Empty;

        // ---- The school's resume form (OJT-07): schooling and the personal details the SIS does not hold.
        // Religion, weight and height are the student's choice; a blank one is left off the resume.
        public string TertiaryYears { get; set; } = string.Empty;

        public string SeniorHighStrand { get; set; } = string.Empty;

        public string SeniorHighSchool { get; set; } = string.Empty;

        public string SeniorHighAddress { get; set; } = string.Empty;

        public string SeniorHighYears { get; set; } = string.Empty;

        public string JuniorHighSchool { get; set; } = string.Empty;

        public string JuniorHighAddress { get; set; } = string.Empty;

        public string JuniorHighYears { get; set; } = string.Empty;

        public string Religion { get; set; } = string.Empty;

        public string Weight { get; set; } = string.Empty;

        public string Height { get; set; } = string.Empty;

        /// <summary>The 2 x 2 picture. Without one, the form prints its empty picture box.</summary>
        public Guid? PhotoFileId { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<ResumeItem> Items { get; set; } = new List<ResumeItem>();
    }

    public class ResumeItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid ResumeProfileId { get; set; }

        public ResumeProfile? ResumeProfile { get; set; }

        public ResumeSection Section { get; set; }

        public string Title { get; set; } = string.Empty;

        public string Details { get; set; } = string.Empty;

        public DateOnly? DateFrom { get; set; }

        public DateOnly? DateTo { get; set; }

        public int SortOrder { get; set; }
    }
}
