namespace SENGENSystem.Server.Domain
{
    // OJT Monitoring subsystem enums. All are persisted as strings, so the names are the contract:
    // append new members, never rename existing ones.

    /// <summary>Where a student's OJT stands for the term (one <see cref="StudentOjt"/> per term).</summary>
    public enum OjtStatus
    {
        /// <summary>No placement has been marked ready yet.</summary>
        NotStarted = 0,

        /// <summary>At least one placement started; hours are still owed.</summary>
        InProgress = 1,

        /// <summary>The Academic Head marked the OJT complete (OJT-32). DTR and journal are read-only.</summary>
        Completed = 2
    }

    /// <summary>One agency (HTE) assignment. A student has at most one live placement at a time (BR-O10).</summary>
    public enum PlacementStatus
    {
        /// <summary>Establishment details and MOA are being prepared; no time in yet.</summary>
        Preparing = 0,

        /// <summary>Marked ready for OJT with a start date (OJT-15); time in opens on the start date.</summary>
        Ready = 1,

        /// <summary>Ended by the Academic Head before the hours were complete (OJT-35). Never reopened (BR-O15).</summary>
        Terminated = 2,

        /// <summary>The OJT was completed while this placement was the live one.</summary>
        Completed = 3
    }

    /// <summary>The Academic Head's review of the establishment details the student entered (OJT-10).</summary>
    public enum EstablishmentReview
    {
        Draft = 0,
        Submitted = 1,
        Returned = 2,
        Confirmed = 3
    }

    /// <summary>The memorandum of agreement's life cycle (OJT-12).</summary>
    public enum MoaStatus
    {
        None = 0,
        Generated = 1,
        ReleasedAtAdminOffice = 2,
        Signed = 3,

        /// <summary>Cancelled to correct the establishment details; a new MOA is needed (BR-O7).</summary>
        Cancelled = 4,

        /// <summary>The placement it covered was terminated (BR-O15).</summary>
        Terminated = 5,

        /// <summary>The student uploaded the agency's own signed MOA; the Academic Head has not checked it yet.</summary>
        AgencySubmitted = 6,

        /// <summary>The agency's own terms (its MOA, before signing) wait for the school to accept them.</summary>
        AgencyTermsSubmitted = 7,

        /// <summary>The school accepted the agency's terms. Both partners now sign the agency's MOA on paper.</summary>
        AgencyTermsAccepted = 8
    }

    /// <summary>A duty day's review state. Only Approved days count toward the required hours (BR-O8).</summary>
    public enum DutyDayStatus
    {
        /// <summary>The student is still timing in/out or writing the journal.</summary>
        Open = 0,

        /// <summary>Sent to the Academic Head for review.</summary>
        Submitted = 1,

        /// <summary>Returned with remarks; the student corrects and submits again.</summary>
        Returned = 2,

        /// <summary>Approved and locked (BR-O9).</summary>
        Approved = 3
    }

    public enum OjtDocumentType
    {
        MedicalCertificate = 0,
        ParentalConsent = 1,
        SignedMoa = 2,
        SignedDtr = 3,
        HteEvaluation = 4,
        CertificateOfCompletion = 5,
        TerminationSupport = 6,

        /// <summary>The agency's own MOA, used instead of the school's template.</summary>
        AgencyMoa = 7,

        /// <summary>The agency's terms or MOA as the agency gave it, for the school to read before signing.</summary>
        AgencyTerms = 8
    }

    public enum TerminationReason
    {
        AgencyClosedOrStopped = 0,
        AgencyRequest = 1,
        StudentRequest = 2,
        Misconduct = 3,
        HealthOrSafety = 4,
        Other = 5
    }

    public enum ResumeSection
    {
        Education = 0,
        Experience = 1,
        Skill = 2,
        Training = 3,
        Affiliation = 4,
        Reference = 5,
        Award = 6,
        Certification = 7
    }
}
