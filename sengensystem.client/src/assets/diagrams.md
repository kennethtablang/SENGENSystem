# SEN-GEN Diagrams and Tables

**Flowcharts of the current process, use case diagrams, ERD, database schema, Likert scale and ISO/IEC 25010**

| | |
|---|---|
| **Images** | PNG files in `assets/diagrams/`, rendered at print resolution (about 200 dpi at full width). |
| **ERD and schema source** | Generated directly from the system's Entity Framework Core model, so they match the actual SQL Server database. |
| **ISO 25010 and Likert source** | Generated from the system's built-in questionnaire (`Features/Survey/SurveyContent.cs`). |

## Figure list

| Figure | File | Use in the paper |
|---|---|---|
| As-is flowchart: document submission | `flowchart-asis-1-document-submission.png` | Chapter IV, current procedures |
| As-is flowchart: registration | `flowchart-asis-2-registration.png` | Chapter IV, current procedures |
| As-is flowchart: subject enlistment and payment | `flowchart-asis-3-subject-enlistment.png` | Chapter IV, current procedures |
| As-is flowchart: faculty loading | `flowchart-asis-4-faculty-loading.png` | Chapter IV, current procedures |
| As-is flowchart: class scheduling and schedule release | `flowchart-asis-5-class-scheduling.png` | Chapter IV, current procedures |
| To-be flowchart: enrollment, parts (a) and (b) | `flowchart-tobe-1a-enrollment.png`, `flowchart-tobe-1b-enrollment.png` | Appendix G |
| To-be flowchart: scheduling and publishing | `flowchart-tobe-2-scheduling-publishing.png` | Appendix G |
| Use case diagram, system overview | `usecase-0-overview.png` | Chapter III / IV |
| Use case diagram, Student | `usecase-1-student.png` | Chapter III / IV |
| Use case diagram, Faculty Member | `usecase-2-faculty-member.png` | Chapter III / IV |
| Use case diagram, Admission Officer | `usecase-3-admission-officer.png` | Chapter III / IV |
| Use case diagram, Registrar | `usecase-4-registrar.png` | Chapter III / IV |
| Use case diagram, Academic Head | `usecase-5-academic-head.png` | Chapter III / IV |
| Use case diagram, School Admin | `usecase-6-school-admin.png` | Chapter III / IV |
| Use case diagram, Super Admin | `usecase-7-super-admin.png` | Chapter III / IV |
| Entity relationship diagram (ERD) | `erd-sengen.png` | Chapter III |
| Database schema (five modules) | `schema-1-…` to `schema-5-…png` | Chapter III |
| Five-point Likert scale and interpretation | `likert-scale.png` | Chapter III |
| ISO/IEC 25010 quality model | `iso25010-quality-model.png` | Chapter III |
| ISO/IEC 25010 survey instrument | `iso25010-survey-instrument.png` | Chapter III / Appendix |

---

## 1. Flowcharts of the Current Enrollment and Scheduling Process (As-Is)

> **Verify before submission.** These flowcharts are built from the procedures documented in Chapters I to III: the June 10, 2026 interviews, direct observation, and analysis of the institutional documents. Check the order of steps against your interview notes, in particular **when the class schedule is plotted relative to enlistment**.

The current process is drawn as one flowchart per area so that each fits on a page at a readable size. Every box names the person who performs the step; slanted boxes are paper forms or records, diamonds are decisions, and dashed arrows are steps that repeat.

### Figure: Document submission

> ![As-is document submission flowchart](diagrams/flowchart-asis-1-document-submission.png)

The student goes to the campus and submits the admission papers to the Admission Officer: Form 138/137, the PSA birth certificate and the certificate of good moral character, plus the transcript of records and the transfer credential for transferees. The Admission Officer checks each paper against a checklist kept in a spreadsheet. When papers are missing, the officer notes them and the student must return later, so the loop repeats until the papers are complete. The papers are then filed in the student's folder.

### Figure: Registration

> ![As-is registration flowchart](diagrams/flowchart-asis-2-registration.png)

New students and transferees fill out a paper Student Information Sheet (SIS) by hand, and the Admission Officer **manually encodes** it into the school's records, a step that can introduce data-entry and capitalization errors. Returning students go to the Registrar, who looks up their record and checks their standing.

### Figure: Subject enlistment and payment

> ![As-is subject enlistment flowchart](diagrams/flowchart-asis-3-subject-enlistment.png)

The Registrar verifies the student's eligibility and the subjects the student must take. The student asks which sections still have slots, and the Registrar checks the section counts **one transaction at a time**. If the section is full, the student chooses another section or waits, and the inquiry repeats. When a slot is available, the Registrar records the enlistment and **updates the section count by hand**. The Cashier assesses the fees and receives the tuition or down payment, the student receives an official receipt and registration form, and the Registrar marks the student as officially enrolled. Payment is outside the scope of SEN-GEN and is shown only to complete the process.

### Figure: Faculty loading

> ![As-is faculty loading flowchart](diagrams/flowchart-asis-4-faculty-loading.png)

The Registrar consolidates the Student Master List and the subjects and units per student. From these, the Academic Head determines which sections to open and assigns teaching loads under STI's loading guidelines through **informal coordination**, with no tool to show whether the loads are balanced. The assignments are written in the **Confirmation of Faculty Loading**, which each faculty member reviews and signs.

### Figure: Class scheduling and schedule release

> ![As-is class scheduling flowchart](diagrams/flowchart-asis-5-class-scheduling.png)

The Academic Head **plots each class on a spreadsheet grid**, assigning a room, a day and a time, then **cross-checks** rooms, faculty and sections for overlaps by hand. Each conflict found means revising the grid and coordinating with the faculty again. The finished grid becomes the **Class Scheduling Grid** and the **Room Utilization Report**, and the Registrar posts the schedule and gives copies to faculty and students. A conflict discovered **after** release, such as two classes arriving at the same room, must be corrected and everyone affected notified again before classes start.

Together the five flowcharts show the inefficiencies identified in the background of the study: every step requires the student to be present, the same information is written and then re-encoded, slot availability is known only by asking the Registrar, and scheduling conflicts are found late and by hand.

---

## 2. Use Case Diagrams

The use case diagrams show the functions each of the system's roles performs, following UML notation. Actors are shown as stick figures outside the **SEN-GEN System** boundary, use cases as ellipses inside it, and lines as associations. Dashed arrows marked «include» show a use case that always runs as part of another. For example, *Request a seat in a section* always includes *Check eligibility, prerequisites and conflicts*. The overview diagram shows all seven actors against the system's main modules, and one diagram per role lists that role's use cases.

> ![Use case overview](diagrams/usecase-0-overview.png)
>
> ![Student](diagrams/usecase-1-student.png)
>
> ![Faculty Member](diagrams/usecase-2-faculty-member.png)
>
> ![Admission Officer](diagrams/usecase-3-admission-officer.png)
>
> ![Registrar](diagrams/usecase-4-registrar.png)
>
> ![Academic Head](diagrams/usecase-5-academic-head.png)
>
> ![School Admin](diagrams/usecase-6-school-admin.png)
>
> ![Super Admin](diagrams/usecase-7-super-admin.png)

> **Note for Chapter III.** The text describes "use case diagrams for each of the six user roles". The built system has a seventh role, **Super Admin**, who manages user accounts, system parameters and the evaluation survey. Either mention it as a seventh actor, or describe it as an administrative account above the School Admin.

---

## 3. Entity Relationship Diagram (ERD)

> ![ERD](diagrams/erd-sengen.png)

The ERD shows the 35 entities of SEN-GEN grouped into five modules: accounts, security, feedback and audit; student enrollment; academic setup and curriculum; faculty load, scheduling and enlistment; and the evaluation survey. Each entity box shows its primary key (PK), foreign keys (FK) and unique keys (UQ). The remaining attributes are counted and listed in full in the database schema. Relationships use **crow's-foot notation**: a double bar marks the "exactly one" side, a circle with a crow's foot marks the "zero or many" side, and a circle with a bar marks "zero or one".

The central entities are:

- **StudentRegistrations**, the digital SIS, linked to its document checklist, term activations, transferee evaluation, academic records and seat requests;
- **Subjects**, linked to curricula, prerequisites, faculty loads and sections;
- **Sections** and **ScheduleAssignments**, the classes and their placements in rooms and time slots produced by the CSP engine;
- **Users**, linked to faculty profiles, notifications and survey invitations.

## 4. Database Schema and Data Dictionary

The SQL Server database of SEN-GEN has **35 tables** and **42 foreign-key relationships**, generated from the Entity Framework Core model (`AppDbContextModelSnapshot.cs`). The schema is shown in five figures, one per module, and each table is listed below. *Key:* PK = primary key, FK = foreign key, UQ = unique.

### Accounts, Security, Notifications, Feedback and Audit

> ![Database schema: Accounts, Security, Notifications, Feedback and Audit](diagrams/schema-1-accounts-security-audit.png)

#### Users

Every login account (staff, faculty and students) with role, password hash, 2FA and session state.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| AvatarUpdatedAtUtc | datetime2 | Yes |  |  |
| CreatedAtUtc | datetime2 | No |  |  |
| Email | nvarchar(256) | No | UQ |  |
| EmailChangeExpiresUtc | datetime2 | Yes |  |  |
| EmailChangeTokenHash | nvarchar(88) | Yes |  |  |
| FailedLoginCount | int | No |  |  |
| FirstName | nvarchar(100) | No |  |  |
| IsActive | bit | No |  |  |
| LastName | nvarchar(100) | No |  |  |
| LockedOutUntilUtc | datetime2 | Yes |  |  |
| MustChangePassword | bit | No |  |  |
| PasswordHash | nvarchar(max) | No |  |  |
| PasswordResetExpiresUtc | datetime2 | Yes |  |  |
| PasswordResetTokenHash | nvarchar(88) | Yes |  |  |
| PendingEmail | nvarchar(256) | Yes |  |  |
| ProgramHeadOf | nvarchar(20) | Yes | UQ |  |
| Role | nvarchar(30) | No |  |  |
| SessionVersion | int | No |  |  |
| TermsAcceptedAtUtc | datetime2 | Yes |  |  |
| TwoFactorAttempts | int | No |  |  |
| TwoFactorChallengeHash | nvarchar(88) | Yes |  |  |
| TwoFactorCodeExpiresUtc | datetime2 | Yes |  |  |
| TwoFactorCodeHash | nvarchar(88) | Yes |  |  |
| TwoFactorEnabled | bit | No |  |  |

#### UserAvatars

Profile picture of a user, stored one-to-one with the account.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| UserId | uniqueidentifier | No | PK, FK | Users.Id |
| Content | varbinary(max) | No |  |  |
| ContentType | nvarchar(20) | No |  |  |
| UpdatedAtUtc | datetime2 | No |  |  |

#### Notifications

In-app (bell) notices addressed to a user.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Body | nvarchar(500) | No |  |  |
| CreatedAtUtc | datetime2 | No |  |  |
| IsRead | bit | No |  |  |
| Kind | nvarchar(30) | No |  |  |
| LinkTo | nvarchar(200) | Yes |  |  |
| Title | nvarchar(160) | No |  |  |
| UserId | uniqueidentifier | No | FK | Users.Id |

#### OutboxEmails

Queued outgoing emails with delivery status and retry information.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Attempts | int | No |  |  |
| CreatedAtUtc | datetime2 | No |  |  |
| DedupeKey | nvarchar(200) | Yes |  |  |
| HtmlBody | nvarchar(max) | No |  |  |
| Kind | nvarchar(60) | No |  |  |
| LastError | nvarchar(500) | Yes |  |  |
| NextAttemptAtUtc | datetime2 | No |  |  |
| SentAtUtc | datetime2 | Yes |  |  |
| Status | nvarchar(20) | No |  |  |
| Subject | nvarchar(300) | No |  |  |
| ToEmail | nvarchar(256) | No |  |  |
| ToName | nvarchar(200) | No |  |  |

#### AuditEntries

Accountability log of every data-changing action, with actor and timestamp.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Action | nvarchar(40) | No |  |  |
| ActorName | nvarchar(201) | No |  |  |
| ActorRole | nvarchar(30) | No |  |  |
| ActorUserId | uniqueidentifier | Yes |  |  |
| EntityId | nvarchar(60) | Yes |  |  |
| EntityType | nvarchar(60) | Yes |  |  |
| IpAddress | nvarchar(45) | Yes |  |  |
| OccurredAtUtc | datetime2 | No |  |  |
| Summary | nvarchar(500) | No |  |  |

#### SystemSettings

Institution-wide parameters such as the section seat cap, unit ceiling and engine budgets.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | int | No | PK |  |
| ClassDayStartMinutes | int | No |  |  |
| EnlistmentOpen | bit | No |  |  |
| GapSaturationHours | float | No |  |  |
| InstitutionName | nvarchar(120) | No |  |  |
| LabTeachingCreditFactor | float | No |  |  |
| MaxEnlistmentUnitsPerStudent | int | No |  |  |
| MinSectionEnrollment | int | No |  |  |
| ScheduleMaxStepsThousands | int | No |  |  |
| ScheduleTimeBudgetSeconds | int | No |  |  |
| SectionCapacityCap | int | No |  |  |
| TermActivationOpen | bit | No |  |  |
| UpdatedAtUtc | datetime2 | No |  |  |
| UpdatedByUserId | uniqueidentifier | Yes |  |  |
| WeightIdleGap | float | No |  |  |
| WeightPreference | float | No |  |  |
| WeightRoomFit | float | No |  |  |

*Check constraint:* `[Id] = 1 AND [SectionCapacityCap] >= 1`

#### FeedbackReports

A bug report, suggestion or other feedback sent by a user, with its status, the reply to the reporter and an internal note.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| BrowserInfo | nvarchar(300) | Yes |  |  |
| ClosedAtUtc | datetime2 | Yes |  |  |
| CreatedAtUtc | datetime2 | No |  |  |
| Description | nvarchar(4000) | No |  |  |
| HandledBy | nvarchar(201) | Yes |  |  |
| InternalNote | nvarchar(2000) | Yes |  |  |
| Kind | nvarchar(20) | No |  |  |
| PagePath | nvarchar(200) | Yes |  |  |
| Reference | nvarchar(12) | No | UQ |  |
| ReporterEmail | nvarchar(256) | No |  |  |
| ReporterName | nvarchar(201) | No |  |  |
| ReporterRole | nvarchar(30) | No |  |  |
| ReporterUserId | uniqueidentifier | No | FK | Users.Id |
| ResponseToReporter | nvarchar(2000) | Yes |  |  |
| RowVersion | rowversion | No |  |  |
| Severity | nvarchar(20) | Yes |  |  |
| Status | nvarchar(20) | No |  |  |
| Title | nvarchar(150) | No |  |  |
| UpdatedAtUtc | datetime2 | No |  |  |

#### FeedbackScreenshots

The optional screenshot attached to a feedback report, stored one-to-one with the report.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| FeedbackReportId | uniqueidentifier | No | PK, FK | FeedbackReports.Id |
| Content | varbinary(max) | No |  |  |
| ContentType | nvarchar(30) | No |  |  |

### Student Enrollment

> ![Database schema: Student Enrollment](diagrams/schema-2-student-enrollment.png)

#### StudentRegistrations

The digital Student Information Sheet (SIS) of a student for a term, including consent and pre-authorization state.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| AddressLine | nvarchar(200) | No |  |  |
| Barangay | nvarchar(160) | No |  |  |
| Birthplace | nvarchar(160) | No |  |  |
| Citizenship | nvarchar(60) | No |  |  |
| CityMunicipality | nvarchar(120) | No |  |  |
| CivilStatus | nvarchar(20) | No |  |  |
| CreatedAtUtc | datetime2 | No |  |  |
| DateOfBirth | date | No |  |  |
| Email | nvarchar(256) | No |  |  |
| FatherMobile | nvarchar(20) | No |  |  |
| FatherName | nvarchar(160) | No |  |  |
| FirstName | nvarchar(100) | No |  |  |
| Gender | nvarchar(10) | No |  |  |
| GuardianMobile | nvarchar(20) | No |  |  |
| GuardianName | nvarchar(160) | No |  |  |
| GuardianRelationship | nvarchar(10) | No |  |  |
| IsPreAuthorized | bit | No |  |  |
| LastName | nvarchar(100) | No |  |  |
| LastRemindedAtUtc | datetime2 | Yes |  |  |
| LastSchoolLevel | nvarchar(30) | No |  |  |
| LastTerm | nvarchar(10) | No |  |  |
| MiddleName | nvarchar(100) | No |  |  |
| MobileNumber | nvarchar(20) | No |  |  |
| MotherMobile | nvarchar(20) | No |  |  |
| MotherName | nvarchar(160) | No |  |  |
| OfficialStudentNumber | nvarchar(30) | Yes | UQ |  |
| OfficialStudentNumberSetAtUtc | datetime2 | Yes |  |  |
| OfficialStudentNumberSetByUserId | uniqueidentifier | Yes |  |  |
| PreAuthorizedAtUtc | datetime2 | Yes |  |  |
| PreAuthorizedByUserId | uniqueidentifier | Yes |  |  |
| Program | nvarchar(10) | No |  |  |
| Province | nvarchar(120) | No |  |  |
| ReferredBy | nvarchar(160) | Yes |  |  |
| SchoolName | nvarchar(200) | No |  |  |
| SchoolProgram | nvarchar(200) | No |  |  |
| SchoolYear | nvarchar(20) | No |  |  |
| SemesterId | uniqueidentifier | No | FK | Semesters.Id |
| Status | nvarchar(20) | No |  |  |
| StudentNumber | nvarchar(20) | No | UQ |  |
| StudentType | nvarchar(20) | No |  |  |
| TermsAcceptedAtUtc | datetime2 | Yes |  |  |
| UserId | uniqueidentifier | Yes | FK, UQ | Users.Id |
| YearGradeLastAttended | nvarchar(20) | No |  |  |
| YearLevel | int | No |  |  |
| YearLevelSetAtUtc | datetime2 | Yes |  |  |
| YearLevelSetByUserId | uniqueidentifier | Yes |  |  |
| ZipCode | nvarchar(10) | No |  |  |

#### RegistrationDocuments

One row per admission requirement on a student's document checklist.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| RequirementCode | nvarchar(40) | No |  |  |
| Status | nvarchar(20) | No |  |  |
| StudentRegistrationId | uniqueidentifier | No | FK | StudentRegistrations.Id |
| SubmittedOn | date | Yes |  |  |
| UpdatedAtUtc | datetime2 | Yes |  |  |
| VerifiedByUserId | uniqueidentifier | Yes |  |  |

*Unique together:* StudentRegistrationId, RequirementCode

#### AdmissionRequirements

Catalog of admission papers and the student types they apply to.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| AcceptsCertificateOfGrades | bit | No |  |  |
| AppliesToNewStudents | bit | No |  |  |
| AppliesToTransferees | bit | No |  |  |
| Code | nvarchar(40) | No | UQ |  |
| CreatedAtUtc | datetime2 | No |  |  |
| Description | nvarchar(500) | Yes |  |  |
| IsActive | bit | No |  |  |
| IsRequiredForAuthorization | bit | No |  |  |
| Name | nvarchar(150) | No |  |  |
| SortOrder | int | No |  |  |

#### AdmissionRequirementPrograms

The programs each admission requirement applies to.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| AdmissionRequirementId | uniqueidentifier | No | FK | AdmissionRequirements.Id |
| Program | nvarchar(10) | No |  |  |

*Unique together:* AdmissionRequirementId, Program

#### TermActivations

A returning student's request to activate a new term, and its validation.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| DeclaredYearLevel | int | Yes |  |  |
| Remarks | nvarchar(500) | Yes |  |  |
| RequestedAtUtc | datetime2 | No |  |  |
| SemesterId | uniqueidentifier | No | FK | Semesters.Id |
| Status | nvarchar(20) | No |  |  |
| StudentRegistrationId | uniqueidentifier | No | FK | StudentRegistrations.Id |
| ValidatedAtUtc | datetime2 | Yes |  |  |
| ValidatedByUserId | uniqueidentifier | Yes |  |  |

#### TransfereeEvaluations

A transferee's credit evaluation against a curriculum.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| AssignedYearLevel | int | No |  |  |
| CreatedAtUtc | datetime2 | No |  |  |
| CurriculumId | uniqueidentifier | Yes | FK | Curricula.Id |
| EvaluatedAtUtc | datetime2 | Yes |  |  |
| EvaluatedByUserId | uniqueidentifier | Yes |  |  |
| RecommendedYearLevel | int | No |  |  |
| Remarks | nvarchar(1000) | Yes |  |  |
| Status | nvarchar(20) | No |  |  |
| StudentRegistrationId | uniqueidentifier | No | FK, UQ | StudentRegistrations.Id |
| UpdatedAtUtc | datetime2 | No |  |  |

#### TransfereeEvaluationItems

The verdict (credited or to take) for each curriculum subject in an evaluation.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Decision | nvarchar(20) | No |  |  |
| SourceGrade | nvarchar(20) | Yes |  |  |
| SourceSubject | nvarchar(150) | Yes |  |  |
| SubjectId | uniqueidentifier | No | FK | Subjects.Id |
| TransfereeEvaluationId | uniqueidentifier | No | FK | TransfereeEvaluations.Id |

*Unique together:* TransfereeEvaluationId, SubjectId

#### StudentSubjectRecords

A student's result per subject and term: passed, failed or dropped.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| RecordedAtUtc | datetime2 | No |  |  |
| RecordedByUserId | uniqueidentifier | Yes |  |  |
| Remarks | nvarchar(500) | Yes |  |  |
| SemesterId | uniqueidentifier | No | FK | Semesters.Id |
| StudentRegistrationId | uniqueidentifier | No | FK | StudentRegistrations.Id |
| SubjectId | uniqueidentifier | No | FK | Subjects.Id |
| UpdatedAtUtc | datetime2 | Yes |  |  |
| Verdict | nvarchar(20) | No |  |  |

*Unique together:* StudentRegistrationId, SubjectId, SemesterId

### Academic Setup and Curriculum

> ![Database schema: Academic Setup and Curriculum](diagrams/schema-3-academic-setup-curriculum.png)

#### SchoolYears

Academic years, one of which is active.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| EndDate | date | No |  |  |
| IsActive | bit | No |  |  |
| Name | nvarchar(60) | No |  |  |
| StartDate | date | No |  |  |

#### Semesters

First/second semesters of a school year, with the enrollment stage of the term.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| ArchivedAtUtc | datetime2 | Yes |  |  |
| EndDate | date | No |  |  |
| EnrollmentStage | nvarchar(30) | No |  |  |
| IsActive | bit | No |  |  |
| IsArchived | bit | No |  |  |
| Name | nvarchar(120) | No |  |  |
| SchoolYearId | uniqueidentifier | Yes | FK | SchoolYears.Id |
| StartDate | date | No |  |  |
| Term | nvarchar(20) | No |  |  |

*Unique together:* SchoolYearId, Term (only where `[SchoolYearId] IS NOT NULL`)

#### Buildings

Campus buildings that group rooms.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Code | nvarchar(20) | Yes |  |  |
| Name | nvarchar(120) | No |  |  |

#### Rooms

Rooms with capacity and room kind (lecture, computer lab, kitchen lab).

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| BuildingId | uniqueidentifier | Yes | FK | Buildings.Id |
| Capacity | int | No |  |  |
| Kind | nvarchar(30) | No |  |  |
| Name | nvarchar(60) | No |  |  |

#### Curricula

Versioned program curricula.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| ArchiveReason | nvarchar(max) | Yes |  |  |
| ArchivedAtUtc | datetime2 | Yes |  |  |
| IsActive | bit | No |  |  |
| IsArchived | bit | No |  |  |
| ProgramCode | nvarchar(20) | No |  |  |
| ProgramName | nvarchar(160) | No |  |  |

#### CurriculumSchoolYears

The school years a curriculum takes effect for.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| CurriculumId | uniqueidentifier | No | FK | Curricula.Id |
| SchoolYearId | uniqueidentifier | No | FK | SchoolYears.Id |

*Unique together:* CurriculumId, SchoolYearId

#### Subjects

Subjects of a curriculum with units, hours, delivery mode, year level and term.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| ArchiveReason | nvarchar(max) | Yes |  |  |
| ArchivedAtUtc | datetime2 | Yes |  |  |
| Code | nvarchar(20) | No |  |  |
| CurriculumId | uniqueidentifier | Yes | FK | Curricula.Id |
| Delivery | nvarchar(30) | No |  |  |
| Hours | int | No |  |  |
| IsArchived | bit | No |  |  |
| LabRoomKind | nvarchar(30) | Yes |  |  |
| LaboratoryHours | int | No |  |  |
| LectureHours | int | No |  |  |
| ProgramCode | nvarchar(20) | No |  |  |
| Term | nvarchar(20) | No |  |  |
| Title | nvarchar(160) | No |  |  |
| Units | int | No |  |  |
| YearLevel | int | No |  |  |

*Unique together:* CurriculumId, Code (only where `[CurriculumId] IS NOT NULL`)

#### SubjectPrerequisites

Prerequisite links between subjects of the same curriculum.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| PrerequisiteSubjectId | uniqueidentifier | No | FK | Subjects.Id |
| SubjectId | uniqueidentifier | No | FK | Subjects.Id |

*Unique together:* SubjectId, PrerequisiteSubjectId

#### ClassSections

Student blocks (program, year level, section) for a semester.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| CreatedAtUtc | datetime2 | No |  |  |
| CurriculumId | uniqueidentifier | Yes | FK | Curricula.Id |
| ProgramCode | nvarchar(20) | No |  |  |
| SectionName | nvarchar(20) | No |  |  |
| SemesterId | uniqueidentifier | No | FK | Semesters.Id |
| YearLevel | int | No |  |  |

*Unique together:* SemesterId, ProgramCode, YearLevel, SectionName

#### TimeSlots

Allowable teaching periods used by the scheduling engine and the board.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Day | int | No |  |  |
| EndMinutes | int | No |  |  |
| IsAllowable | bit | No |  |  |
| StartMinutes | int | No |  |  |

### Faculty Load, Scheduling and Enlistment

> ![Database schema: Faculty Load, Scheduling and Enlistment](diagrams/schema-4-faculty-scheduling-enlistment.png)

#### FacultyProfiles

Teaching profile of a faculty account, including employee ID and maximum load units.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| EmployeeId | nvarchar(20) | No |  |  |
| MaxLoadUnits | int | No |  |  |
| ProgramCode | nvarchar(20) | No |  |  |
| UserId | uniqueidentifier | No | FK, UQ | Users.Id |

#### FacultyTimePreferences

A faculty member's preferred teaching windows.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Day | int | No |  |  |
| EndMinutes | int | No |  |  |
| FacultyProfileId | uniqueidentifier | No | FK | FacultyProfiles.Id |
| StartMinutes | int | No |  |  |

#### FacultyLoadAssignments

Subjects assigned to a faculty member per class section and semester.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| AssignedAtUtc | datetime2 | No |  |  |
| ClassSectionId | uniqueidentifier | No | FK | ClassSections.Id |
| FacultyProfileId | uniqueidentifier | No | FK | FacultyProfiles.Id |
| SemesterId | uniqueidentifier | No | FK | Semesters.Id |
| SubjectId | uniqueidentifier | No | FK | Subjects.Id |

*Unique together:* SubjectId, ClassSectionId

#### Sections

A subject offering (class) for a block in a semester, with capacity and enrolled count.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Block | nvarchar(10) | No |  |  |
| Capacity | int | No |  |  |
| ClassNumber | int | No | UQ |  |
| EnrolledCount | int | No |  |  |
| ProgramCode | nvarchar(20) | No |  |  |
| RowVersion | rowversion | No |  |  |
| SectionCode | nvarchar(60) | No |  |  |
| SemesterId | uniqueidentifier | No | FK | Semesters.Id |
| SubjectId | uniqueidentifier | No | FK | Subjects.Id |
| YearLevel | int | No |  |  |

*Check constraint:* `[EnrolledCount] >= 0 AND [EnrolledCount] <= [Capacity]`

#### ScheduleAssignments

Placement of a class meeting in a room and time slot with a faculty member.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| AmendedAtUtc | datetime2 | Yes |  |  |
| AmendedByUserId | uniqueidentifier | Yes |  |  |
| CreatedAtUtc | datetime2 | No |  |  |
| FacultyProfileId | uniqueidentifier | No | FK | FacultyProfiles.Id |
| FinalizedAtUtc | datetime2 | Yes |  |  |
| IsAmended | bit | No |  |  |
| IsFinalized | bit | No |  |  |
| IsManualOverride | bit | No |  |  |
| IsPublished | bit | No |  |  |
| RoomId | uniqueidentifier | No | FK | Rooms.Id |
| RowVersion | rowversion | No |  |  |
| SectionId | uniqueidentifier | No | FK | Sections.Id |
| SemesterId | uniqueidentifier | No |  |  |
| TimeSlotId | uniqueidentifier | No | FK | TimeSlots.Id |

#### SlotRequests

A student's request for a seat in a section, and the Registrar's decision.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| DecidedAtUtc | datetime2 | Yes |  |  |
| DecidedByUserId | uniqueidentifier | Yes |  |  |
| DropReason | nvarchar(500) | Yes |  |  |
| DroppedAtUtc | datetime2 | Yes |  |  |
| DroppedByUserId | uniqueidentifier | Yes |  |  |
| RejectionReason | nvarchar(500) | Yes |  |  |
| RequestedAtUtc | datetime2 | No |  |  |
| SectionId | uniqueidentifier | No | FK | Sections.Id |
| Status | nvarchar(20) | No |  |  |
| StudentRegistrationId | uniqueidentifier | No | FK | StudentRegistrations.Id |

*Unique together:* StudentRegistrationId, SectionId (only where `[Status] IN ('Requested','Approved')`)

### ISO 25010 Evaluation Survey

> ![Database schema: ISO 25010 Evaluation Survey](diagrams/schema-5-evaluation-survey.png)

#### SurveyCampaigns

The ISO 25010 survey collection window and response goal.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| ClosedAtUtc | datetime2 | Yes |  |  |
| IsOpen | bit | No |  |  |
| LastChangedBy | nvarchar(201) | No |  |  |
| OpenedAtUtc | datetime2 | No |  |  |
| TargetResponses | int | No |  |  |

#### SurveyInvitations

An invitation sent to a user to answer the survey.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| CompletedAtUtc | datetime2 | Yes |  |  |
| InvitedBy | nvarchar(201) | No |  |  |
| Note | nvarchar(500) | Yes |  |  |
| NotifiedAtUtc | datetime2 | Yes |  |  |
| RecipientEmail | nvarchar(256) | No |  |  |
| RecipientName | nvarchar(201) | No |  |  |
| RecipientRole | nvarchar(30) | No |  |  |
| ReminderCount | int | No |  |  |
| SentAtUtc | datetime2 | No |  |  |
| TokenHash | nvarchar(88) | No |  |  |
| UserId | uniqueidentifier | No | FK, UQ | Users.Id |

#### SurveyResponses

A submitted survey response with Likert answers and comments.

| Column | Data type | Null | Key | References |
|---|---|---|---|---|
| Id | uniqueidentifier | No | PK |  |
| Age | int | Yes |  |  |
| AnswersJson | nvarchar(max) | No |  |  |
| Department | nvarchar(120) | No |  |  |
| FurtherComments | nvarchar(4000) | Yes |  |  |
| InvitationId | uniqueidentifier | No | FK, UQ | SurveyInvitations.Id |
| Position | nvarchar(120) | No |  |  |
| RespondentEmail | nvarchar(256) | No |  |  |
| RespondentName | nvarchar(201) | No |  |  |
| RespondentRole | nvarchar(30) | No |  |  |
| Sex | nvarchar(20) | No |  |  |
| SubmittedAtUtc | datetime2 | No |  |  |
| Suggestions | nvarchar(4000) | Yes |  |  |
| YearsUsing | nvarchar(40) | No |  |  |

---

## 5. Likert Scale

> ![Likert scale](diagrams/likert-scale.png)

The ISO 25010 questionnaire uses a five-point Likert scale. The response labels are the ones built into SEN-GEN's survey, in English and Filipino. The weighted mean of the responses is interpreted with the range in the same row.

| Scale | Response (English) | Response (Filipino) | Weighted mean range | Verbal interpretation |
|---|---|---|---|---|
| 5 | Strongly Agree | Lubos na Sang-ayon | 4.50 – 5.00 | Excellent |
| 4 | Agree | Sang-ayon | 3.50 – 4.49 | Very Good |
| 3 | Neutral | Katamtaman | 2.50 – 3.49 | Good |
| 2 | Disagree | Hindi Sang-ayon | 1.50 – 2.49 | Fair |
| 1 | Strongly Disagree | Lubos na Hindi Sang-ayon | 1.00 – 1.49 | Poor |

**Weighted mean:** WM = Σ(f × x) / N, where *f* is the number of respondents who chose a scale point, *x* is the scale value (1–5), and *N* is the total number of responses.

---

## 6. ISO/IEC 25010 Software Quality Model

> ![ISO 25010 quality model](diagrams/iso25010-quality-model.png)

> ![ISO 25010 survey instrument](diagrams/iso25010-survey-instrument.png)

| Quality characteristic | Sub-characteristics | Survey items in SEN-GEN |
|---|---|---|
| Functional Suitability | Functional completeness, functional correctness, functional appropriateness | 2 |
| Performance Efficiency | Time behaviour, resource utilization, capacity | 2 |
| Compatibility | Co-existence, interoperability | 1 |
| Usability | Appropriateness recognizability, learnability, operability, user error protection, user interface aesthetics, accessibility | 2 |
| Reliability | Maturity, availability, fault tolerance, recoverability | 1 |
| Security | Confidentiality, integrity, non-repudiation, accountability, authenticity | 1 |
| Maintainability | Modularity, reusability, analysability, modifiability, testability | 1 |
| Portability | Adaptability, installability, replaceability | 1 |
| **Total** | | **11** |

> **Discrepancy to fix in Chapters I and III.** The paper says SEN-GEN is evaluated on **six** characteristics: functional suitability, performance efficiency, usability, reliability, maintainability and portability. The questionnaire built into the system asks about **eight**, adding **compatibility** and **security**, with 11 items in total. Either update the paper to eight characteristics, or remove the compatibility and security items from the survey before it is sent. The ISO 2023 revision also renames *usability* to *interaction capability* and *portability* to *flexibility*, and adds *safety*. The figure above uses the eight-characteristic names that the paper and the survey use.
