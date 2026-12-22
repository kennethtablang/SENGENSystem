# SEN-GEN OJT Monitoring and Student Clearance: Requirements Specification

Kenneth · Exported December 17, 2026

SEN-GEN gains two subsystems that reuse its student, enrollment and account records: OJT Monitoring tracks each OJT student from resume and MOA to completed hours, and Student Clearance routes each student's semester clearance across school offices.

## Contents

- [Scope and fit with SEN-GEN](#scope-and-fit-with-sen-gen)
- [Users and roles](#users-and-roles)
- [Shared requirements](#shared-requirements)
- [OJT Monitoring Subsystem](#ojt-monitoring-subsystem)
- [Student Clearance Subsystem](#student-clearance-subsystem)
- [Integration requirements](#integration-requirements)
- [Data requirements](#data-requirements)
- [Quality requirements](#quality-requirements)
- [Open questions](#open-questions)
- [Sources](#sources)

## Scope and fit with SEN-GEN

SEN-GEN core stays the single source of student, enrollment and term data. The subsystems never keep their own copy of a student record.

```mermaid
flowchart TB
    CORE["<b>SEN-GEN core (existing)</b><br/>Student records, enrollment and terms,<br/>class schedules, accounts and roles"]
    OJT["<b>OJT Monitoring (new)</b><br/>Required hours set for each program<br/>Resume, MOA, digital DTR, daily journal<br/>Hours approved and monitored"]
    CLR["<b>Student Clearance (new)</b><br/>Requested each semester, opened by Academic Head<br/>Five signatories sign in a fixed order<br/>School Admin signs last"]

    CORE -->|enrollment, program| OJT
    OJT -->|duty hours, grade| CORE
    CORE -->|enrollment, program| CLR
    CLR -->|clearance status| CORE
    OJT -->|completion| CLR
```

- **In scope:** local internships, host training establishment (HTE) records, resume and MOA generation, required hours, digital daily time records (DTR), daily journals with images, office sign-offs, deficiencies and clearance certificates.
- **Out of scope:** HTE logins, internships abroad, payroll or allowances, online payment, and changes to the existing enrollment and scheduling logic beyond the links listed under Integration.

## Users and roles

OJT Monitoring has two users: the Academic Head and students currently taking OJT. The HTE has no account; its details are kept as a record only.

| Role | OJT Monitoring | Student Clearance |
| --- | --- | --- |
| Student taking OJT | Generates a resume, enters establishment details, times in and out, writes the daily journal, sees remaining hours | Requests the clearance and each signature, sees holds, uploads proof |
| Other students | No access | Requests the clearance and each signature, sees holds, uploads proof |
| Academic Head | Sets required hours, generates the MOA, marks students ready for OJT, reviews and approves each duty day, terminates placements | Approves clearance requests, then signs fourth |
| Cashier | No access | Signs first; also posts balances and records promissory notes |
| Admission Officer | No access | Signs second |
| Registrar | No access | Signs third |
| School Admin | No access | Marks the student Fully Cleared as the last signature; also waives items and revokes certificates |
| System administrator | Manages accounts and uploads the resume and MOA templates | Assigns signatories, sets clearance types and the semester period |

## Shared requirements

Both subsystems use one set of services for access, files, notices and audit. Must means required for the first release, Should means planned for it, and Could means optional.

| ID | The system shall | Priority |
| --- | --- | --- |
| SH-01 | Let students and staff sign in with their existing SEN-GEN account. | Must |
| SH-02 | Limit each user to the functions and records of their role, office and program. | Must |
| SH-03 | Show OJT Monitoring only to the Academic Head and to students enrolled in an OJT subject in the current term. | Must |
| SH-04 | Notify users in the system and by email when a status changes or a deadline is near. | Must |
| SH-05 | Record the user, time, old value and new value of every approval, sign-off and correction in a log that no user can edit. | Must |
| SH-06 | Accept PDF, JPG and PNG files up to a set size, and reject other types. | Must |
| SH-07 | Let the administrator change terms, offices and accounts without a code change. | Must |
| SH-08 | Export reports to PDF and Excel. | Should |
| SH-09 | Keep the two subsystems apart from the enrollment dashboard: each has its own overview page at the top of its sidebar group (OJT overview, Clearance overview) with what is waiting for the user, their cards and the way into its pages. The School Admin has no OJT card, count or page; the Super Admin watches OJT. _(Added Dec 23, 2026.)_ | Must |

## OJT Monitoring Subsystem

The Academic Head generates the memorandum of agreement (MOA) and starts each student once it is signed. Only then can the student time in on the digital DTR, and only days the Academic Head approves count toward the required hours.

If a student cannot continue at an agency, the Academic Head terminates that placement. The student then enters a new agency, gets a new MOA and completes only the remaining hours. Agency, establishment and HTE mean the same thing here.

```mermaid
flowchart TD
    A["<b>Student prepares</b><br/>resume, agency"] --> B["<b>MOA generated</b><br/>by Academic Head"]
    B --> C["<b>MOA released</b><br/>at the admin office"]
    C --> D["<b>MOA signed</b><br/>date recorded"]
    D --> E["<b>Ready for OJT</b><br/>by Academic Head"]
    E --> F["<b>Digital DTR</b><br/>and daily journal"]
    F --> G["<b>Review</b><br/>by Academic Head"]
    G -->|returned, or hours remain| F
    G -->|required hours reached| H["<b>Completed</b>"]
    H --> I["<b>Clearance hold</b><br/>lifted on its own"]
    F -->|cannot continue| T["<b>Terminated</b><br/>by Academic Head"]
    T -->|new agency, approved hours kept| A
```

### Functional requirements

| ID | Area | The system shall | Priority |
| --- | --- | --- | --- |
| OJT-01 | Setup | Let the Academic Head set the required OJT hours for each program and term. | Must |
| OJT-02 | Setup | Let the Academic Head set the most hours that count in one day. | Must |
| OJT-03 | Setup | Stop students of a program from starting OJT until its required hours are set. | Must |
| OJT-04 | Setup | When required hours change mid-term, ask the Academic Head whether the change applies to students already on OJT. | Should |
| OJT-05 | Setup | List the students enrolled in an OJT subject, read from SEN-GEN. | Must |
| OJT-06 | Resume | Let the student enter resume details, with name, program and contact data filled in from SEN-GEN. | Must |
| OJT-07 | Resume | Generate the student's resume as a PDF from the school's template. | Must |
| OJT-08 | Resume | Let the student update the details and generate the resume again. | Should |
| OJT-09 | Establishment | Let the student enter the establishment's name, address, name and title of its president or head, supervisor and contact number. | Must |
| OJT-10 | Establishment | Let the Academic Head confirm these details or return them with remarks. | Must |
| OJT-11 | MOA | Let only the Academic Head generate the MOA, filled in automatically from the school's template, the student's record and the confirmed establishment details. | Must |
| OJT-12 | MOA | Let the Academic Head record when the MOA is generated, released at the admin office and signed, and show that status to the student. | Must |
| OJT-13 | MOA | Let the Academic Head upload a scan of the signed MOA. | Should |
| OJT-14 | MOA | Store the medical certificate and parental consent, and show which are missing. | Should |
| OJT-15 | Start | Let the Academic Head mark a specific student ready for OJT with a start date, only after the MOA is recorded as signed. | Must |
| OJT-16 | Start | Keep time in disabled until the student is marked ready and the start date arrives. | Must |
| OJT-17 | Digital DTR | Let the student time in and time out on each duty day, including before and after breaks, using the server's clock. | Must |
| OJT-18 | Digital DTR | Let the student type in a missed time with a reason, and mark it as manual for the Academic Head. | Must |
| OJT-19 | Digital DTR | Compute the hours for each day and the running total. | Must |
| OJT-20 | Digital DTR | Reject times that overlap or are in the future, and cap each day at the daily limit. | Must |
| OJT-21 | Digital DTR | Export a printable monthly DTR for the HTE supervisor to sign. | Should |
| OJT-22 | Digital DTR | Let the student upload a photo of the signed DTR as proof of hours. | Should |
| OJT-23 | Daily journal | Let the student write one journal entry for each duty day, with activities and reflection. | Must |
| OJT-24 | Daily journal | Let the student attach images with captions to each entry, up to a set number. | Must |
| OJT-25 | Daily journal | Let the student save a draft and edit an entry until the day is approved. | Must |
| OJT-26 | Monitoring | Let the Academic Head open a duty day's DTR, journal and images together, then approve it or return it with remarks. | Must |
| OJT-27 | Monitoring | Let the Academic Head approve several days in one action. | Should |
| OJT-28 | Monitoring | Show the Academic Head each student's required, approved, pending and remaining hours, filtered by program and section. | Must |
| OJT-29 | Monitoring | Show the student their own required, approved, pending and remaining hours. | Must |
| OJT-30 | Monitoring | Flag students with three duty days without a time in, or too few days left to finish in the term. | Should |
| OJT-31 | Completion | Let the student upload the signed HTE evaluation and certificate of completion. | Should |
| OJT-32 | Completion | Let the Academic Head mark a student Completed once approved hours reach the required hours. | Must |
| OJT-33 | Reporting | Produce a list of students with MOA status, hours and completion status, by program and term. | Must |
| OJT-34 | Reporting | Export a student's full journal with images as one PDF. | Should |
| OJT-35 | Termination | Let the Academic Head terminate a student's current placement, with a reason, last duty date, details and an optional supporting file. | Must |
| OJT-36 | Termination | Let the student request a termination with a reason, for the Academic Head to decide. | Should |
| OJT-37 | Termination | Disable time in as soon as a placement is terminated, and keep days up to the last duty date open for the Academic Head to review. | Must |
| OJT-38 | New agency | Compute remaining hours as the required hours minus the approved hours from all of the student's agencies. | Must |
| OJT-39 | New agency | After a termination, let the student enter a new agency's name, address and head, then repeat OJT-10 to OJT-16 before time in opens again. | Must |
| OJT-40 | New agency | Show the Academic Head and the student every agency the student has had, with dates, approved hours, MOA status and termination reason. | Must |
| OJT-41 | Reporting | Report terminations by agency, program and reason, so repeated problems at one agency are visible. | Should |

### Business rules

| ID | Rule | Basis |
| --- | --- | --- |
| BR-O1 | Required hours differ by program and are never fixed in code. | School requirement |
| BR-O2 | ITP starts at 320 hours. HRA and HRS stay unset until the Academic Head enters them. | School requirement; ITP figure to be confirmed |
| BR-O3 | If BSIT students are covered, their setting cannot go below 486 hours. | [CMO 25, s. 2015, Sec. 8.3](https://ist.uap.asia/students/internship) |
| BR-O4 | Only the Academic Head generates the MOA. A student cannot generate or download it, and receives it in person at the admin office. | School requirement |
| BR-O5 | A student starts OJT only after the MOA is signed and the Academic Head marks that student ready. | School requirement |
| BR-O6 | A student can time in only between the start date and completion. | School requirement |
| BR-O7 | Establishment details are locked once the MOA is generated. A correction cancels that MOA and needs a new one. | Proposed |
| BR-O8 | A duty day counts only when the Academic Head approves it, and approval needs both a complete DTR and a journal entry. | Proposed |
| BR-O9 | An approved day is locked. The Academic Head can reopen it with a reason. | Proposed |
| BR-O10 | A student has one active agency at a time. A new agency needs a new signed MOA, and approved hours from earlier agencies carry over. | School requirement |
| BR-O11 | Journal images are visible only to the student and the Academic Head. The student confirms the company allows each photo. | Proposed |
| BR-O12 | After completion, the DTR and journal become read-only. | Proposed |
| BR-O13 | Termination ends the placement, not the student's OJT. The OJT stays open until the remaining hours are completed. | School requirement |
| BR-O14 | Only the Academic Head can terminate a placement, and a reason and last duty date are required. | Proposed |
| BR-O15 | A terminated placement cannot be reopened. Its MOA is marked Terminated, and its DTR and journal become read-only once pending days are reviewed. | Proposed |

## Student Clearance Subsystem

Before each semester ends, the student requests a clearance and the Academic Head approves the request, which opens clearance on that student's account. The student then requests each signature in a fixed order: Cashier, Admission Officer, Registrar, Academic Head and School Admin.

Each request joins that signatory's digital queue, so students do not line up in person. If something is missing, the signatory places a hold with a note, and the system emails the note to the student.

```mermaid
flowchart TD
    R["<b>Student requests clearance</b><br/>before semester end"] --> P["<b>Request approved</b><br/>by Academic Head"]
    P --> O["<b>Clearance opens</b><br/>on student account"]
    O --> S1["1. Cashier"]
    S1 --> S2["2. Admission Officer"]
    S2 --> S3["3. Registrar"]
    S3 --> S4["4. Academic Head"]
    S4 --> S5["5. School Admin<br/>final approval"]
    S5 --> Z["<b>Fully Cleared</b><br/>certificate issued"]
```

At each signatory:

```mermaid
flowchart LR
    Q[Student joins the queue] --> K[Papers checked]
    K -->|cleared| S[Signed, next signatory opens]
    K -->|deficiency found| H[Hold, note emailed]
    H -->|settled, then queues again| Q
```

### Signatories

The requirements below use "office" for any of these five signatories. The checks are proposed, so each signatory should confirm their own.

| Order | Signatory | Checks before signing |
| --- | --- | --- |
| 1 | Cashier | No unpaid tuition or fees, or an accepted promissory note |
| 2 | Admission Officer | Admission requirements are complete |
| 3 | Registrar | Student records and required documents are complete |
| 4 | Academic Head | Academic requirements are met, and OJT is complete if the student has an OJT subject |
| 5 | School Admin | The first four have signed and no deficiency is open, then clicks Fully Cleared |

### Functional requirements

| ID | Area | The system shall | Priority |
| --- | --- | --- | --- |
| CLR-01 | Setup | Let the administrator set one clearance period per semester, with an opening date and a closing date on or before the end of the semester. | Must |
| CLR-02 | Setup | Let the administrator assign a user to each of the five signatories, and adjust the list and signing order if the school adds another signatory or clearance type. | Must |
| CLR-03 | Request | Let an enrolled student request a clearance while the period is open. | Must |
| CLR-04 | Deficiencies | Let an office post a deficiency with its type, details, amount or item, due date and how to settle it. | Must |
| CLR-05 | Deficiencies | Let a student upload proof of settlement, and let the office accept or return it. | Must |
| CLR-06 | Deficiencies | Let an office import deficiencies from an Excel file and report rejected rows. | Should |
| CLR-07 | Sign-off | Let a signatory check a student who has requested signing, then sign or hold with a note. | Must |
| CLR-08 | Sign-off | Let a signatory sign in one action for several waiting students who have no open deficiency. | Must |
| CLR-09 | Sign-off | Let the administrator assign a substitute signatory for a date range. | Should |
| CLR-10 | Tracking | Show the student each office's status, the reason for a hold and the next step. | Must |
| CLR-11 | Tracking | Remind students and offices of unsigned items as the closing date nears, then send the School Admin the remaining list. | Should |
| CLR-12 | Approval | Give the School Admin a Fully Cleared button as the final approval, enabled only when the other four items are signed or waived and no deficiency is open. | Must |
| CLR-13 | Approval | Issue a certificate with a unique reference number and a QR code. | Must |
| CLR-14 | Approval | Provide a public check page that shows only the reference number, issue date and validity. | Must |
| CLR-15 | Approval | Let the School Admin revoke a certificate with a reason, so that its QR check then fails. | Must |
| CLR-16 | Financial | Record a promissory note with amount, due date and approver against a cashier deficiency. | Must |
| CLR-17 | Reporting | Report pending items by office, average days to clear and most common deficiencies. | Should |
| CLR-18 | Request | Let the Academic Head approve a clearance request, or decline it with a remark, one at a time or several together. | Must |
| CLR-19 | Request | Open the clearance functions on a student's account only after the Academic Head approves the request. | Must |
| CLR-20 | Sign-off | Let the student request signing from one signatory at a time, and enable the next request only after the current signatory signs. | Must |
| CLR-21 | Sign-off | Let the student request signing again from the same signatory after settling a deficiency. | Must |
| CLR-22 | Sign-off | Place each signing request in that signatory's digital queue, in the order received, with a queue number. | Must |
| CLR-23 | Deficiencies | Let every signatory post deficiencies as soon as a clearance opens, so the student can start settling them before that signatory's turn. | Should |
| CLR-24 | Queue | Show the student their queue number, how many students are ahead, and a status of Waiting, Being checked, On hold or Signed. | Must |
| CLR-25 | Queue | Let a signatory open the next student in the queue, and lock that request so a substitute cannot process it at the same time. | Must |
| CLR-26 | Notes | Require a note on every hold, listing what the student must submit or accomplish, with a due date if there is one. | Must |
| CLR-27 | Notes | Email the note to the student when the hold is saved, and show the same note on the student's clearance page. | Must |
| CLR-28 | Queue | Take a held student out of the queue, and add the student to the end when they request signing again. | Must |
| CLR-29 | Notes | Retry failed emails, and show the signatory when a note could not be delivered. | Should |
| CLR-30 | Notes | Let a signatory save common notes and reuse them, such as a list of missing documents. | Should |
| CLR-31 | Approval | Show the School Admin a summary beside the Fully Cleared button, with each signatory's name, signing date and any waived item. | Must |
| CLR-32 | Approval | After the School Admin clicks Fully Cleared and confirms, set the clearance status to Fully Cleared, issue the certificate and email the student. | Must |

### Business rules

| ID | Rule | Basis |
| --- | --- | --- |
| BR-C1 | Clearance status never blocks a student from a periodic or final exam. | [RA 11984, Sec. 4](https://lawphil.net/statutes/repacts/ra2024/ra_11984_2024.html) protects disadvantaged students; applying it to everyone is proposed |
| BR-C2 | Unpaid fees may hold the release of records and credentials, and the school may ask for a promissory note. | [RA 11984, Sec. 4](https://lawphil.net/statutes/repacts/ra2024/ra_11984_2024.html) |
| BR-C3 | A hold needs at least one open deficiency. An item cannot be cleared while one is open. | Proposed |
| BR-C4 | A signatory acts only for an assigned office and never on their own clearance. | Proposed |
| BR-C5 | Only the School Admin can waive an item, with a written reason. | Proposed |
| BR-C6 | A sign-off can be reversed, with a reason, until the School Admin's final approval. Reversing one also removes the signatures after it. After final approval, only revocation applies. | Proposed |
| BR-C7 | A student has one clearance per type and term. One still unsigned at closing stays open and is marked late. | Proposed |
| BR-C8 | A clearance needs the Cashier, Admission Officer, Registrar, Academic Head and School Admin. | School requirement |
| BR-C9 | Signing follows a fixed order: Cashier, Admission Officer, Registrar, Academic Head, then School Admin. | School requirement |
| BR-C10 | A clearance opens only when the student requests it and the Academic Head approves the request. This approval is separate from the Academic Head's signature. | School requirement |
| BR-C11 | A signatory can sign only after the student requests it. | School requirement |
| BR-C12 | Each signatory has a separate queue, served first come, first served. | School requirement |
| BR-C13 | A hold cannot be saved without a note, and the note always goes to the student by email. | School requirement |
| BR-C14 | A student who settles a hold gets a new queue number at the end of the queue. | Proposed |
| BR-C15 | Only the School Admin can mark a student Fully Cleared. Until then, the student is not cleared, even with four signatures. | School requirement |

## Integration requirements

The subsystems read core data and write back three results: duty hours, the internship grade and clearance status.

| ID | From | To | Requirement | Priority |
| --- | --- | --- | --- | --- |
| INT-01 | SEN-GEN core | Both | Read student, program, section, term and enrollment status by student ID, without duplicating them. | Must |
| INT-02 | SEN-GEN core | OJT | List students enrolled in an internship subject as eligible for placement. | Must |
| INT-03 | OJT | Scheduling | Pass approved OJT duty days and times to the generative scheduler as unavailable time for that student. | Should |
| INT-04 | OJT | SEN-GEN core | Post the final internship grade after the Academic Head confirms it. | Should |
| INT-05 | OJT | Clearance | Show an unfinished OJT on the clearance as a note with the hours remaining. It does not hold the clearance. _(Changed Dec 19, 2026; it was a deficiency under the Academic Head.)_ | Must |
| INT-06 | Clearance | Enrollment | Show the student's clearance status and open deficiencies to enrollment staff for the next term. | Must |
| INT-07 | Clearance | Clearance | Show no OJT note for students with no OJT subject in the covered term. | Must |

## Data requirements

The design adds 30 tables. PK marks a primary key, FK a foreign key and UQ a unique constraint; Student, Program, Term, Enrollment and User already belong to SEN-GEN core.

### OJT Monitoring tables

| Table | Main columns | Key constraint |
| --- | --- | --- |
| OjtRequirement | RequirementId PK, ProgramId FK, TermId FK, RequiredHours, MaxHoursPerDay, SetBy FK | UQ ProgramId + TermId; RequiredHours above zero |
| DocumentTemplate | TemplateId PK, TemplateType, VersionNo, FileId FK, IsActive | UQ TemplateType + VersionNo; one active per type |
| ResumeProfile | ResumeId PK, StudentId FK, Objective, PhotoFileId FK, UpdatedAt | UQ StudentId |
| ResumeItem | ResumeItemId PK, ResumeId FK, Section, Title, Details, DateFrom, DateTo, SortOrder | DateTo not before DateFrom |
| HostEstablishment | HteId PK, Name, Address, HeadName, HeadTitle, ContactNo | UQ Name + Address |
| StudentOjt | OjtId PK, EnrollmentId FK, RequiredHours, Status, CompletedAt, FinalGrade | UQ EnrollmentId |
| Placement | PlacementId PK, OjtId FK, PlacementNo, HteId FK, SupervisorName, Status, MarkedReadyBy FK, MarkedReadyAt, StartDate, EndDate | UQ OjtId + PlacementNo; one active row per OjtId |
| PlacementTermination | PlacementId PK and FK, ReasonType, Details, RequestedBy FK, LastDutyDate, TerminatedBy FK, TerminatedAt, FileId FK | One row per placement; LastDutyDate not before StartDate |
| Moa | MoaId PK, PlacementId FK, TemplateId FK, MoaNo, HeadName, HeadTitle, HteName, HteAddress, GeneratedBy FK, GeneratedAt, ReleasedAt, SignedAt, SignedFileId FK, Status | UQ MoaNo; one active row per PlacementId |
| PlacementDocument | DocumentId PK, PlacementId FK, DocumentType, CoverDate, FileId FK, Status, Remarks | UQ PlacementId + DocumentType + CoverDate |
| DtrDay | DtrId PK, PlacementId FK, WorkDate, Status, ReviewedBy FK, ReviewedAt, Remarks | UQ PlacementId + WorkDate |
| DtrPunch | PunchId PK, DtrId FK, TimeIn, TimeOut, IsManual, ManualReason | TimeOut after TimeIn; reason required when manual |
| DailyJournal | JournalId PK, DtrId FK, Activities, Reflection, UpdatedAt | UQ DtrId |
| JournalImage | JournalId FK, FileId FK, Caption, SortOrder | PK JournalId + FileId |

StudentOjt holds the required hours once, and each agency is a Placement row under it. Remaining hours are computed across all placements and never stored, so they cannot fall out of step after a transfer.

Moa keeps its own copy of the head's name and the establishment details, so a signed agreement never changes when the establishment record does. DtrPunch allows several in and out pairs a day, which covers breaks and split shifts.

### Student Clearance tables

| Table | Main columns | Key constraint |
| --- | --- | --- |
| Office | OfficeId PK, Name, IsActive | UQ Name |
| OfficeSignatory | SignatoryId PK, OfficeId FK, UserId FK, ValidFrom, ValidTo | ValidTo after ValidFrom |
| ClearanceType | ClearanceTypeId PK, Name, IsActive | UQ Name |
| ClearanceTypeOffice | ClearanceTypeId FK, OfficeId FK, SignOrder | PK ClearanceTypeId + OfficeId |
| ClearancePeriod | PeriodId PK, TermId FK, ClearanceTypeId FK, OpenDate, CloseDate | UQ TermId + ClearanceTypeId; CloseDate after OpenDate |
| Clearance | ClearanceId PK, StudentId FK, PeriodId FK, Status, RequestedAt, ApprovedBy FK, ApprovedAt, DeclineReason, CompletedAt, IsLate | UQ StudentId + PeriodId |
| ClearanceItem | ItemId PK, ClearanceId FK, OfficeId FK, SignOrder, Status, SignedBy FK, SignedAt, WaiveReason | UQ ClearanceId + OfficeId |
| Deficiency | DeficiencyId PK, StudentId FK, OfficeId FK, TermId FK, Category, Details, Amount, DueDate, ProofFileId FK, Status | Amount is zero or more |
| PromissoryNote | NoteId PK, DeficiencyId FK, Amount, DueDate, ApprovedBy FK, FileId FK, Status | Amount not above the deficiency amount |
| ClearanceCertificate | CertificateId PK, ClearanceId FK, ReferenceNo, IssuedAt, RevokedAt, RevokeReason | UQ ReferenceNo |
| SigningRequest | RequestId PK, ItemId FK, QueueNo, Status, RequestedAt, OpenedBy FK, OpenedAt, ClosedAt | One open row per ItemId; QueueNo counts up per office and period |
| HoldNote | NoteId PK, RequestId FK, Message, DueDate, WrittenBy FK, CreatedAt, EmailId FK | UQ RequestId; Message required |

### Shared tables

| Table | Main columns | Key constraint |
| --- | --- | --- |
| FileAttachment | FileId PK, FileName, MimeType, SizeBytes, StoragePath, UploadedBy FK, IsSensitive | Allowed MIME types only |
| AuditLog | AuditId PK, UserId FK, TableName, RecordId, Action, OldValue, NewValue, LoggedAt | Insert only |
| Notification | NotificationId PK, UserId FK, Message, CreatedAt, ReadAt | None beyond keys |
| EmailLog | EmailId PK, UserId FK, ToAddress, Subject, Body, Status, Attempts, SentAt | Status is Pending, Sent or Failed |

## Quality requirements

Targets follow the ISO/IEC 25010 characteristics, so they can feed the same evaluation SEN-GEN already uses. The numbers are proposed and need confirming against real enrollment.

| ID | Characteristic | Requirement | How it is checked |
| --- | --- | --- | --- |
| NFR-01 | Functional suitability | Every Must requirement passes at least one black box test case. | Test case matrix by requirement ID |
| NFR-02 | Performance efficiency | 95% of pages load within 3 seconds with 200 users online. | Load test |
| NFR-03 | Performance efficiency | Approving 200 clearance requests in one action finishes within 10 seconds. | Timed run on test data |
| NFR-04 | Compatibility | All functions work on the latest two versions of Chrome, Edge, Firefox and Safari. | Cross-browser test |
| NFR-05 | Usability | A first-time student finds which offices are holding the clearance within 1 minute, in 9 of 10 trials. | Observed task test |
| NFR-06 | Usability | Student pages, including time in and journal image upload, work on a 360-pixel-wide phone screen. | Device test |
| NFR-07 | Reliability | The system is available 99% of the time during clearance periods. | Uptime log |
| NFR-08 | Reliability | Daily backups restore fully within 4 hours. | Restore drill each term |
| NFR-09 | Security | Traffic uses HTTPS, passwords are salted and hashed, and sessions end after 15 idle minutes. | Configuration review |
| NFR-10 | Security | A user who changes a record ID in a URL cannot open another person's record. | Access control test |
| NFR-11 | Security | Medical certificates are encrypted at rest, and each view is logged. | Storage and log review |
| NFR-12 | Maintainability | Adding an office or clearance type, or changing required hours, needs no code change. | Demonstration |
| NFR-13 | Portability | The release installs on a clean server from written steps within 2 hours. | Timed install |
| NFR-14 | Performance efficiency | A hold note is emailed within 2 minutes, and queue positions refresh within 30 seconds. | Timed test with the email log |

### Data privacy

- Health and education details are sensitive personal information under [RA 10173, Sec. 3(l)](https://www.privacy.gov.ph/data-privacy-act/). Medical certificates are visible only to the student and the Academic Head.
- The system collects only what each step needs, and deletes or anonymizes files after the retention period the school sets.
- Access logs can be exported by date and student. A notifiable breach must reach the National Privacy Commission [within 72 hours](https://privacy.gov.ph/?p=68).

## Open questions

These answers change the requirements above, so settle them before design starts.

- [ ] What are the resume and MOA templates? Their fields decide the final columns of ResumeProfile, ResumeItem and Moa.
- [ ] Is one MOA issued per student, or can one MOA cover several students at the same establishment? The design assumes one per student.
- [ ] Who signs the MOA for the school, and must it be notarized before the student starts?
- [ ] How many OJT hours do HRA and HRS require, and is 320 the official figure for ITP?
- [ ] With no HTE account, is a photo of the signed DTR enough proof of hours? If so, OJT-22 becomes a Must.
- [ ] What is the daily limit for countable hours, and do rest days, holidays and night shifts count?
- [ ] Which internship rules apply to ITP, HRA and HRS? CMO 104 covers higher education programs.
- [ ] Does the thesis adviser approve adding both subsystems to the approved scope, objectives and evaluation instrument?
- [ ] Does SEN-GEN already store grades? INT-04 depends on it.
- [ ] Must the Cashier, Admission Officer and Registrar sign one after another, or may these three check at the same time? What does each of the five signatories check?
- [ ] Does an incomplete clearance block next-term enrollment, or only warn staff?
- [ ] Does an approved promissory note clear the cashier item, or keep it on hold?
- [ ] How long may the school keep resumes, medical certificates, journal images and clearance records?
- [ ] Which edition of ISO/IEC 25010 does the manuscript use? The 2023 edition renames some characteristics.
- [ ] Do approved hours still count when the student was terminated for misconduct?
- [ ] If the remaining hours run past the end of the semester, does the student get an incomplete grade or enroll in the OJT subject again?
- [ ] What does the Academic Head check before approving a clearance request, and when may a request be declined?
- [ ] Which email address receives clearance notes, the student's school account or a personal one, and which mail service will send them?
- [ ] After settling a hold, does the student go to the end of the queue or return to the front?

## Sources

CHED's own copy of CMO 104 could not be opened, so the MOA, medical certificate and consent items in OJT-14 and the notarization question follow two university documents that adopt it. Check the original order before citing.

- [USTP Internship Manual](https://www.ustp.edu.ph//wp-content/uploads/2020/06/Internship-Manual_25Jan19-1.pdf), adopted from CMO 104, s. 2017
- [UP Diliman Memo MLT-18-126](https://ofa.upd.edu.ph/wp-content/uploads/2018/04/Memo-No.-MLT-18-126.-Guidelines-on-Practicum-or-Internship-Program-in-the-Philippines-UPD-Academic-Field-Activity-Type-1A.pdf), adapted from CMO 104, s. 2017
- [UA&P internship FAQ](https://ist.uap.asia/students/internship), quoting CMO 25, s. 2015, Sec. 8.3
- [RA 11984, No Permit, No Exam Prohibition Act](https://lawphil.net/statutes/repacts/ra2024/ra_11984_2024.html)
- [RA 10173, Data Privacy Act of 2012](https://www.privacy.gov.ph/data-privacy-act/)
- [National Privacy Commission, breach notification](https://privacy.gov.ph/?p=68)
