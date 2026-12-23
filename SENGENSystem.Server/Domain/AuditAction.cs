namespace SENGENSystem.Server.Domain
{
    /// <summary>
    /// Categories of security- and data-relevant actions recorded in the audit trail
    /// (FR-AUD-01). Values are persisted as strings, so their names are the stable
    /// contract — append new members, never renumber existing ones.
    /// </summary>
    public enum AuditAction
    {
        // Currently wired
        AccountRegistered = 1,
        ProfileUpdated = 2,
        PasswordChanged = 3,
        ScheduleGenerated = 4,

        // Reserved for upcoming slices (kept here so the contract is visible)
        ScheduleOverridden = 5,
        SchedulePublished = 6,
        DocumentChecklistUpdated = 7,
        SlotRequested = 8,
        SlotApproved = 9,
        SlotRejected = 10,
        UserAccountCreated = 11,
        UserAccountUpdated = 12,
        UserAccountDeactivated = 13,
        NotificationDispatched = 14,

        // Authentication events (appended — earlier values are a fixed contract)
        LoginSucceeded = 15,
        LoginFailed = 16,

        // Student registration & term activation (SIS, FR-SIS)
        StudentRegistered = 17,
        RegistrationConfirmed = 18,
        TermActivationRequested = 19,
        TermActivationValidated = 20,

        // Academic setup — school years, semesters, buildings, rooms
        SchoolYearSaved = 21,
        SemesterSaved = 22,
        BuildingSaved = 23,
        RoomSaved = 24,

        // Curriculum & subjects
        CurriculumSaved = 25,
        SubjectSaved = 26,

        // Faculty load management
        FacultyLoadSaved = 27,

        // Academic setup — class sections (student blocks)
        ClassSectionSaved = 28,

        // Student identity & pre-authorization (FR-ENL-05, FR-PRE-02/04)
        StudentAccountLinked = 29,
        StudentPreAuthorized = 30,

        // Pre-enrollment ETL import (FR-PRE-01)
        PreEnrollmentImported = 31,

        // Faculty time-slot preferences (FR-SCHED-03)
        FacultyPreferencesSaved = 32,

        // Self-service account recovery & email change (FR-AUTH)
        PasswordResetRequested = 33,
        PasswordResetCompleted = 34,
        EmailChangeRequested = 35,
        EmailChanged = 36,

        // Scheduling engine diagnostics (FR-SCHED-07)
        ScheduleGenerationFailed = 37,

        // Archiving — subjects retired on curriculum changes, semester schedules at term end
        SubjectArchived = 38,
        SubjectRestored = 39,
        ScheduleArchived = 40,

        // Bulk data export — the one-workbook semester bundle (FR-RPT-02)
        SemesterExported = 41,

        // Bulk data export — the system parameters / setup master-data workbook
        SystemParametersExported = 42,

        // System parameters management (FR-SCHED-05) — the scheduling engine's inputs
        SectionCapacityCapChanged = 43,
        TimeSlotSaved = 44,
        FacultyLoadLimitChanged = 45,

        // Archiving — curricula retired instead of deleted, keeping their subjects and history
        CurriculumArchived = 46,
        CurriculumRestored = 47,

        // Enrollment cycle — the Registrar moving a term from one stage to the next
        EnrollmentStageChanged = 48,

        // Schedule finalization — the Academic Head signing off a draft as ready to publish,
        // and reopening it for further edits (FR-SCHED-06)
        ScheduleFinalized = 49,
        ScheduleReopened = 50,

        // Admission Officer records the official student number issued by the separate
        // student-records system against a SIS registration (FR-SIS)
        StudentNumberAssigned = 51,

        // Configurable admission-requirement catalog (FR-DOC-01) — add/edit/archive the papers
        // and choose which programs each applies to
        RequirementCreated = 52,
        RequirementUpdated = 53,
        RequirementArchived = 54,

        // A student login account provisioned from a SIS submission / term activation, with a
        // system-generated temporary password the student must change on first sign-in
        StudentAccountProvisioned = 55,

        // Academic Head tunes the scheduling engine's soft-constraint weights (FR-SCHED-03/-05)
        SoftConstraintWeightsChanged = 56,

        // Manual override of a section's seat cap to complete a section (FR-ENL-03) — Registrar,
        // Academic Head, or School Admin raises Section.Capacity above the institutional default
        SectionCapacityOverridden = 57,

        // School Admin tunes the institutional enrollment/enlistment and scheduling-engine
        // parameters (FR-SCHED-05, FR-ENL) — enlistment open/close, unit ceilings, engine budgets
        SystemParametersUpdated = 58,

        // Two-factor authentication (opt-in email one-time code, FR-AUTH)
        TwoFactorEnabled = 59,
        TwoFactorDisabled = 60,
        TwoFactorChallengeIssued = 61,
        TwoFactorFailed = 62,

        // ISO/IEC 25010 rating survey — Super Admin dispatch and respondent submissions
        SurveyInvitationsSent = 63,
        SurveyResponseSubmitted = 64,
        SurveyRemindersSent = 65,
        SurveyInvitationWithdrawn = 66,
        SurveyCollectionChanged = 67,

        // A published class was changed after publication (FR-PUB-04). Distinct from
        // ScheduleOverridden: the people already told the old time have to be told again.
        ScheduleAmended = 68,

        // Registrar's per-subject credit evaluation of a transferee against the target
        // curriculum (FR-EVAL) — saved decisions, and the completed evaluation that
        // clears them for enlistment
        TransfereeEvaluationSaved = 69,
        TransfereeEvaluationCompleted = 70,
        TransfereeEvaluationReopened = 71,

        // A student's year level was set — automatically on registration/activation, or by
        // hand when staff corrected the derivation (FR-SIS)
        YearLevelAssigned = 72,

        // Enlistment reversals (FR-ENL-04). Kept apart from SlotRequested so the trail can answer
        // "did they take the seat back?" — which it could not while a cancellation was recorded as
        // a request. SlotDropped is the only action that returns a seat to a section.
        SlotCancelled = 73,
        SlotDropped = 74,

        // Academic history (FR-ENL-01/06) — the Registrar recording how a subject a student sat for
        // ended. Kept apart from the transferee evaluation, which rules on subjects passed
        // *elsewhere*: these are subjects taken here, and they are what prerequisites, repeats, and
        // the year-level ladder are answered from.
        AcademicRecordSaved = 75,
        AcademicRecordImported = 76,

        // A prerequisite gate refused a seat request or an approval. Audited because it is the one
        // enlistment refusal a student cannot resolve themselves — the trail is how the Registrar
        // finds out the rule fired and whether the history behind it is wrong.
        PrerequisiteBlocked = 77,

        // F-04: a student corrected their own SIS while it was still awaiting confirmation. Kept
        // apart from a staff correction so the trail shows whose hand changed the record.
        RegistrationSelfCorrected = 78,

        // F-08 follow-up: a section's EnrolledCount was corrected to the count of its live approved
        // requests. Audited with the before/after figures because it is the one write to the
        // counter that does not correspond to a seat being taken or given back.
        SeatCountReconciled = 79,

        // FR-DOC-02: a requirement checklist spreadsheet applied in bulk. One summary entry per
        // import; each student it changed also gets its own DocumentChecklistUpdated entry.
        DocumentChecklistImported = 80,

        // In-app bug reports and feedback. Submitted is the user's own entry; Updated is an admin
        // changing its status or reply — the step that tells the reporter what happened.
        FeedbackSubmitted = 81,
        FeedbackUpdated = 82,

        // A Registrar or Admission Officer changed a student's SIS details. The student's own edits
        // stay RegistrationSelfCorrected. Both record each field's value before and after.
        RegistrationUpdatedByStaff = 83,

        // The Registrar rejected a registration (it leaves the queue), or restored a rejected one
        // to Submitted so it is reviewed again (FR-SIS-18).
        RegistrationRejected = 84,
        RegistrationRestored = 85,

        // OJT Monitoring subsystem (OJT-01..41) — setup, resume, establishment and MOA, start,
        // DTR corrections, duty-day reviews, completion and terminations (SH-05)
        OjtRequirementSaved = 86,
        OjtSubjectFlagged = 87,
        OjtResumeSaved = 88,
        OjtEstablishmentSubmitted = 89,
        OjtEstablishmentReviewed = 90,
        OjtMoaGenerated = 91,
        OjtMoaStatusChanged = 92,
        OjtMarkedReady = 93,
        OjtManualTimeEntered = 94,
        OjtDutyDaySubmitted = 95,
        OjtDutyDayReviewed = 96,
        OjtDutyDayReopened = 97,
        OjtCompleted = 98,
        OjtPlacementTerminated = 99,
        OjtTerminationRequested = 100,
        OjtDocumentUploaded = 101,
        SensitiveFileViewed = 102,

        // Student Clearance subsystem (CLR-01..32) — setup, requests, sign-offs, holds, waivers,
        // final approval, certificates and deficiencies (SH-05)
        ClearanceSetupChanged = 103,
        ClearanceRequested = 104,
        ClearanceRequestDecided = 105,
        ClearanceSigningRequested = 106,
        ClearanceSigned = 107,
        ClearanceHeld = 108,
        ClearanceSignOffReversed = 109,
        ClearanceItemWaived = 110,
        ClearanceFullyCleared = 111,
        ClearanceCertificateRevoked = 112,
        DeficiencyPosted = 113,
        DeficiencyUpdated = 114,
        PromissoryNoteRecorded = 115,
        OjtTemplateSaved = 116,
        OjtTimeCorrected = 117,
        OjtDutyScheduleSaved = 118,

        /// <summary>The audit trail itself was exported to Excel.</summary>
        AuditTrailExported = 119,

        /// <summary>The Academic Head let a student with an unfinished clearance enter the term, or took that back.</summary>
        ClearanceOverrideChanged = 120,

        // Backup of uploaded files: prepared, downloaded, files removed afterwards, settings
        FileBackupPrepared = 121,
        FileBackupDownloaded = 122,
        FileBackupFilesRemoved = 123,
        FileBackupSettingsChanged = 124,

        /// <summary>A function was turned on or off for a role.</summary>
        RoleAccessChanged = 125,

        /// <summary>The Academic Head made a faculty member an OJT Coordinator, or ended it.</summary>
        OjtCoordinatorChanged = 126,

        /// <summary>The Registrar moved a student to another course (a shiftee, FR-SIS-22).</summary>
        ProgramShifted = 127,

        /// <summary>The Registrar let a student go over the unit limit for a term, or changed that overload (FR-ENL-26).</summary>
        UnitOverloadGranted = 128,

        /// <summary>The Registrar removed a student's unit overload (FR-ENL-26).</summary>
        UnitOverloadRemoved = 129,

        /// <summary>The Super Admin turned Owlie AI on or off (FR-HELP-01).</summary>
        OwlieSettingsChanged = 130
    }
}
