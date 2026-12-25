namespace SENGENSystem.Server.Domain
{
    // Student Clearance subsystem. Enums are persisted as strings: append, never rename.

    /// <summary>
    /// What an office means to the system, beyond its name. Most offices only sign; three carry
    /// rules: the Cashier records promissory notes, the Academic Head sees the OJT hours left
    /// (INT-05), and the School Admin office gives the final "Fully Cleared" approval (CLR-12).
    /// </summary>
    public enum ClearanceOfficeKind
    {
        Other = 0,
        Cashier = 1,
        Admission = 2,
        Registrar = 3,
        AcademicHead = 4,
        SchoolAdmin = 5
    }

    /// <summary>Which box a quick note fills (CLR-30).</summary>
    public enum ClearanceNoteUse
    {
        /// <summary>The message sent with a hold.</summary>
        Hold = 0,

        /// <summary>A posted deficiency: the title is its category, the message its details.</summary>
        Deficiency = 1,

        /// <summary>Why a student's proof is returned.</summary>
        ReturnProof = 2,

        /// <summary>The remark when a deficiency is marked settled.</summary>
        Settle = 3
    }

    public enum ClearanceStatus
    {
        /// <summary>The student asked; the Academic Head has not decided (BR-C10).</summary>
        Requested = 0,

        Declined = 1,

        /// <summary>Approved: the student can request signatures in order.</summary>
        Open = 2,

        /// <summary>The School Admin gave final approval; a certificate was issued (CLR-32).</summary>
        FullyCleared = 3
    }

    public enum ClearanceItemStatus
    {
        /// <summary>An earlier signatory has not signed yet (BR-C9).</summary>
        Locked = 0,

        /// <summary>The student may request this signature now (CLR-20).</summary>
        Ready = 1,

        /// <summary>In the signatory's queue (CLR-22).</summary>
        Waiting = 2,

        /// <summary>Opened by a signatory and locked to them (CLR-25).</summary>
        BeingChecked = 3,

        /// <summary>Held with a note; the student settles it, then requests again (CLR-21).</summary>
        OnHold = 4,

        Signed = 5,

        /// <summary>Waived by the School Admin with a reason (BR-C5).</summary>
        Waived = 6
    }

    public enum SigningRequestStatus
    {
        Waiting = 0,
        BeingChecked = 1,
        Signed = 2,
        OnHold = 3,
        Cancelled = 4
    }

    public enum DeficiencyStatus
    {
        Open = 0,

        /// <summary>The student uploaded proof; the office has not accepted it yet. Still counts as open.</summary>
        ProofSubmitted = 1,

        Settled = 2,

        /// <summary>A Cashier deficiency covered by an accepted promissory note (BR-C2, CLR-16).</summary>
        PromissoryNote = 3,

        Waived = 4
    }

    public enum DeficiencySource
    {
        /// <summary>Posted by an office.</summary>
        Manual = 0,

        /// <summary>Raised from a hold note, so every hold has an open deficiency behind it (BR-C3).</summary>
        Hold = 1,

        /// <summary>Old rows only: an unfinished OJT used to hold the clearance. It is a note now (INT-05).</summary>
        Ojt = 2
    }

    /// <summary>A signatory office in the clearance (spec "Office" + "ClearanceTypeOffice").</summary>
    public class ClearanceOffice
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public ClearanceOfficeKind Kind { get; set; } = ClearanceOfficeKind.Other;

        /// <summary>Signing order, 1 first. The School Admin office always signs last.</summary>
        public int SignOrder { get; set; }

        public bool IsActive { get; set; } = true;

        /// <summary>Where students find the office, e.g. "Ground floor, beside the lobby" (NFR-05).</summary>
        public string? Location { get; set; }

        /// <summary>When it signs, e.g. "Mon–Fri, 8:00 AM–5:00 PM". Free text: offices keep different hours.</summary>
        public string? OfficeHours { get; set; }
    }

    /// <summary>
    /// A kind of clearance, such as the semester clearance or one for graduating students (CLR-02).
    /// Each has its own period in a term and its own offices; a student has one per type and term (BR-C7).
    /// </summary>
    public class ClearanceType
    {
        /// <summary>The semester clearance every school starts with.</summary>
        public static readonly Guid DefaultId = new("c1ea0000-0000-4000-8000-000000000001");

        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;

        public ICollection<ClearanceTypeOffice> Offices { get; set; } = new List<ClearanceTypeOffice>();
    }

    /// <summary>An office that signs a type of clearance. The order comes from the office itself.</summary>
    public class ClearanceTypeOffice
    {
        public Guid ClearanceTypeId { get; set; }

        public ClearanceType? ClearanceType { get; set; }

        public Guid OfficeId { get; set; }

        public ClearanceOffice? Office { get; set; }
    }

    /// <summary>
    /// A user assigned to act for an office (CLR-02). A dated row with <see cref="IsSubstitute"/>
    /// covers leave (CLR-09). No dates means "always".
    /// </summary>
    public class ClearanceSignatory
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid OfficeId { get; set; }

        public ClearanceOffice? Office { get; set; }

        public Guid UserId { get; set; }

        public User? User { get; set; }

        public DateOnly? ValidFrom { get; set; }

        public DateOnly? ValidTo { get; set; }

        public bool IsSubstitute { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public bool IsValidOn(DateOnly day) =>
            (ValidFrom is null || ValidFrom <= day) && (ValidTo is null || ValidTo >= day);
    }

    /// <summary>The one window of a clearance type in a semester (CLR-01).</summary>
    public class ClearancePeriod
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid SemesterId { get; set; }

        public Semester? Semester { get; set; }

        public Guid ClearanceTypeId { get; set; } = ClearanceType.DefaultId;

        public ClearanceType? ClearanceType { get; set; }

        public DateOnly OpenDate { get; set; }

        public DateOnly CloseDate { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public bool IsOpenOn(DateOnly day) => OpenDate <= day && day <= CloseDate;
    }

    /// <summary>A student's clearance for one period, so one per type and term (BR-C7).</summary>
    public class Clearance
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentRegistrationId { get; set; }

        public StudentRegistration? StudentRegistration { get; set; }

        public Guid PeriodId { get; set; }

        public ClearancePeriod? Period { get; set; }

        public ClearanceStatus Status { get; set; } = ClearanceStatus.Requested;

        public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

        public Guid? DecidedByUserId { get; set; }

        public DateTime? DecidedAtUtc { get; set; }

        public string? DeclineReason { get; set; }

        public DateTime? CompletedAtUtc { get; set; }

        public Guid? CompletedByUserId { get; set; }

        /// <summary>Still unsigned when the period closed (BR-C7).</summary>
        public bool IsLate { get; set; }

        public ICollection<ClearanceItem> Items { get; set; } = new List<ClearanceItem>();
    }

    /// <summary>One office's line on a clearance.</summary>
    public class ClearanceItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid ClearanceId { get; set; }

        public Clearance? Clearance { get; set; }

        public Guid OfficeId { get; set; }

        public ClearanceOffice? Office { get; set; }

        public int SignOrder { get; set; }

        public ClearanceItemStatus Status { get; set; } = ClearanceItemStatus.Locked;

        public Guid? SignedByUserId { get; set; }

        public string? SignedByName { get; set; }

        public DateTime? SignedAtUtc { get; set; }

        public string? WaiveReason { get; set; }

        public Guid? WaivedByUserId { get; set; }

        public ICollection<SigningRequest> Requests { get; set; } = new List<SigningRequest>();

        public bool IsDone => Status is ClearanceItemStatus.Signed or ClearanceItemStatus.Waived;
    }

    /// <summary>
    /// One trip through an office's digital queue (CLR-22). A hold closes the request; the student
    /// requests again and gets a new number at the end of the queue (BR-C14).
    /// </summary>
    public class SigningRequest
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid ItemId { get; set; }

        public ClearanceItem? Item { get; set; }

        /// <summary>Denormalized from the item so the queue reads without a join chain.</summary>
        public Guid OfficeId { get; set; }

        public Guid PeriodId { get; set; }

        /// <summary>Counts up per office and period.</summary>
        public int QueueNo { get; set; }

        public SigningRequestStatus Status { get; set; } = SigningRequestStatus.Waiting;

        public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

        public Guid? OpenedByUserId { get; set; }

        public string? OpenedByName { get; set; }

        public DateTime? OpenedAtUtc { get; set; }

        public DateTime? ClosedAtUtc { get; set; }

        // ---- Hold note (CLR-26/27, BR-C13) ----
        public string? HoldMessage { get; set; }

        public DateOnly? HoldDueDate { get; set; }

        public Guid? HoldWrittenByUserId { get; set; }

        /// <summary>The queued email carrying the note, so the signatory can see if it failed (CLR-29).</summary>
        public Guid? HoldEmailId { get; set; }
    }

    /// <summary>Something a student must settle with an office (CLR-04).</summary>
    public class Deficiency
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentRegistrationId { get; set; }

        public StudentRegistration? StudentRegistration { get; set; }

        public Guid OfficeId { get; set; }

        public ClearanceOffice? Office { get; set; }

        public Guid SemesterId { get; set; }

        public string Category { get; set; } = string.Empty;

        public string Details { get; set; } = string.Empty;

        public decimal? Amount { get; set; }

        public DateOnly? DueDate { get; set; }

        public string? HowToSettle { get; set; }

        public DeficiencyStatus Status { get; set; } = DeficiencyStatus.Open;

        public DeficiencySource Source { get; set; } = DeficiencySource.Manual;

        // ---- Proof of settlement (CLR-05) ----
        public Guid? ProofFileId { get; set; }

        public string? ProofNote { get; set; }

        public DateTime? ProofSubmittedAtUtc { get; set; }

        public string? ReviewRemarks { get; set; }

        public Guid CreatedByUserId { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public Guid? ResolvedByUserId { get; set; }

        public DateTime? ResolvedAtUtc { get; set; }

        public bool IsOpen => Status is DeficiencyStatus.Open or DeficiencyStatus.ProofSubmitted;
    }

    /// <summary>A promissory note against a Cashier deficiency (CLR-16).</summary>
    public class PromissoryNote
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid DeficiencyId { get; set; }

        public Deficiency? Deficiency { get; set; }

        public decimal Amount { get; set; }

        public DateOnly DueDate { get; set; }

        public Guid ApprovedByUserId { get; set; }

        public string ApprovedByName { get; set; } = string.Empty;

        public Guid? FileId { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>The clearance certificate (CLR-13/14/15). Its reference number is what the QR code checks.</summary>
    public class ClearanceCertificate
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid ClearanceId { get; set; }

        public Clearance? Clearance { get; set; }

        public string ReferenceNo { get; set; } = string.Empty;

        public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime? RevokedAtUtc { get; set; }

        public string? RevokeReason { get; set; }

        public Guid? RevokedByUserId { get; set; }
    }

    /// <summary>
    /// The Academic Head let a student into a term although an earlier term's clearance is unfinished.
    /// It covers that one term: the clearance still has to be finished before the next.
    /// </summary>
    public class ClearanceOverride
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid StudentRegistrationId { get; set; }

        public StudentRegistration? StudentRegistration { get; set; }

        /// <summary>The term the student may enter.</summary>
        public Guid SemesterId { get; set; }

        public string Reason { get; set; } = string.Empty;

        public Guid GrantedByUserId { get; set; }

        public string GrantedByName { get; set; } = string.Empty;

        public DateTime GrantedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>A reusable hold note an office saved, e.g. a list of missing documents (CLR-30).</summary>
    public class ClearanceNoteTemplate
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid OfficeId { get; set; }

        public string Title { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;

        /// <summary>Notes saved before there was a choice were hold messages.</summary>
        public ClearanceNoteUse Use { get; set; } = ClearanceNoteUse.Hold;

        public Guid CreatedByUserId { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
