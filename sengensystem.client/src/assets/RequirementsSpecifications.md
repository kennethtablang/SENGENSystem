# SEN-GEN — Requirements Specifications

**SEN-GEN: Student Enrollment and Constraint Satisfaction Problem–Based Generative Class Scheduling Engine for STI Alaminos**

| | |
|---|---|
| **Source document** | `SEN-GEN_Revised_Enrollment_v22.docx` (June 2026) |
| **Researcher / Developer** | Kenneth Rey Rallustian Tablang |
| **Methodology** | Agile — Feature-Driven Development (FDD) |
| **Code architecture** | Vertical Slice Architecture (VSA) — one slice per FDD feature |
| **Evaluation standard** | ISO/IEC 25010:2023 |
| **Status** | ✅ Complete — reviewed for completeness and internal consistency |
| **Last synchronized with code** | 15 December 2026 (bug report and feedback module, FR-FDBK, added); earlier full sync 28 July 2026 — re-derived from the slices, domain entities, migrations, and routes actually present in the repository |

---

## 1. Purpose and Scope

SEN-GEN is a web-based platform for STI Alaminos that digitizes the first three of the four enrollment stages — **(1) document submission, (2) registration (Student Information Sheet), (3) subject enlistment** — and automatically generates conflict-free class schedules using a **Constraint Satisfaction Problem (CSP)** engine. Stage 4 (**tuition payment**) is explicitly out of scope and remains with the institution's existing cashiering process.

The system replaces paper SIS forms, spreadsheet document checklists, manual slot allocation, and handcrafted schedules with a single, role-differentiated platform where students can browse published schedules, check real-time slot availability, and enlist in their required subjects from any internet-connected device.

### 1.1 Objectives (from the study)

1. Identify the current procedures in student enrollment and class schedule management at STI Alaminos.
2. Describe the features of the proposed Student Enrollment with Generative Scheduling System.
3. Test the usability of the proposed system using the ISO 25010 software quality standard.

---

## 2. User Roles (RBAC)

The system enforces **Role-Based Access Control** with six institutional roles, plus a **Super Admin** technical role that owns the research-evaluation surface. Every user interacts only with the functions and data appropriate to their institutional responsibility.

| # | Role | Responsibilities in SEN-GEN |
|---|------|------------------------------|
| 1 | **School Admin** | Institutional system configuration, system parameters, user account management, full analytics visibility |
| 2 | **Academic Head** | Schedule generation, program-level schedule review, faculty load monitoring and compliance, manual schedule overrides, enrollment-cycle stage control, user account management |
| 3 | **Registrar** | Document submission verification, registration data management, ETL-based pre-enrollment import, enlistment (slot) approvals, schedule publishing, reporting |
| 4 | **Admission Officer** | Pre-authorization of incoming/returning students, admission requirements catalog and checklist management, term-activation validation, recording official student numbers |
| 5 | **Faculty Member** | View assigned teaching schedules and section enrollment counts, receive automated notifications |
| 6 | **Student** | Submit enrollment requirements, complete digital SIS registration, browse published schedules, check real-time slot availability, perform subject enlistment |
| 7 | **Super Admin** | *(technical/research role)* Everything a School Admin reaches, **plus** the ISO/IEC 25010 rating-survey dispatch and results (FR-EVAL) |

**Elevation rule (`Common/Auth/SchoolAdminClaimsTransformation`).** A **School Admin** is granted every role's claims *except* `SuperAdmin`, so the admin sidebar shows every institutional function without duplicating role lists on each endpoint. A **Super Admin** is granted every role including `SchoolAdmin`. Super-admin-only screens are withheld from the School Admin wildcard by an explicit `hideFor` in `features/shell/nav.js`.

---

## 3. Functional Requirements

Requirement IDs are grouped by module. Each module maps to one FDD feature set and one (or more) vertical slice(s) in the codebase.

**Implementation status legend:** ✅ Done · 🟡 Partial · ⬜ Planned. Status reflects the code actually present in this repository, not intent.

### FR-AUTH — Authentication & User Management

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-AUTH-01 | The system shall allow students to register an account (self-service) with name, email address, and password. | ✅ |
| FR-AUTH-02 | Registration shall require explicit **terms-and-conditions acknowledgment**, and the acknowledgment timestamp shall be persisted (addresses documented apply.sti.edu gap). | ✅ |
| FR-AUTH-03 | The system shall **enforce proper name capitalization** on registration input (addresses documented apply.sti.edu gap). | ✅ |
| FR-AUTH-04 | The system shall **validate all registration inputs** (required fields, email format, password strength) and present clear validation prompts for incomplete/invalid entries (addresses documented apply.sti.edu gap). | ✅ |
| FR-AUTH-05 | The system shall authenticate users via email + password login and issue a session token (JWT) carrying the user's role. | ✅ |
| FR-AUTH-06 | Passwords shall be stored only as salted cryptographic hashes — never in plain text (RA 10173 Data Privacy Act). | ✅ |
| FR-AUTH-07 | The Super Admin shall be able to create, update, deactivate, and assign roles to user accounts for all roles; no other role (School Admin included) has user management. | ✅ |
| FR-AUTH-08 | Every API endpoint shall be guarded by role-based authorization middleware; users must never access functions or data outside their role. | ✅ |
| FR-AUTH-09 | Duplicate account registration (same email) shall be rejected with a clear message. | ✅ |
| FR-AUTH-10 | Users shall be able to **recover their own account** without staff intervention: a self-service forgot-password flow that emails a single-use, time-limited reset link. | ✅ |
| FR-AUTH-11 | Users shall be able to **change their own email address**, confirmed by a link sent to the new mailbox before the change takes effect. | ✅ |
| FR-AUTH-12 | Users shall be able to enable **opt-in two-factor authentication** — sign-in then requires a one-time code emailed to the account address. | ✅ |
| FR-AUTH-13 | Student login accounts shall be **provisioned by the system from the SIS submission** (students are not required to self-register), issued a system-generated temporary password that **must be changed at first sign-in**. | ✅ |
| FR-AUTH-14 | A student shall be able to look up **their own assigned student number** in their profile, alongside the program and year level their enlistment is scoped to. | ✅ |

*Built: `Features/Auth` (Register, Login, TwoFactor, Me, ForgotPassword) + `Features/Profile` (UpdateProfile, ChangePassword, ChangeEmail, TwoFactor); client `features/auth`, `features/profile`. FR-AUTH-08 complete: every slice now exists and every endpoint carries JWT bearer authentication plus a `RequireRole` policy (or an intentional `AllowAnonymous` for the public SIS/login/survey flows); cross-role access attempts were verified to return 403 across the documents, pre-authorization, enlistment, approvals, dashboard, reports, and preferences endpoints. FR-AUTH-07 user management built: `Features/UserManagement` (account CRUD — create/update/deactivate/reactivate/reset-password across all roles, with guards against deactivating the last active School Admin) + client `features/users` at `/users`.*

*Account-lifecycle additions: **FR-AUTH-10/11** — `Features/Auth/ForgotPassword` (`POST /api/auth/forgot-password`, `POST /api/auth/reset-password`) and `Features/Profile/ChangeEmail` issue hashed, single-use, expiring tokens (`Common/Auth/OneTimeToken`); the forgot-password response is deliberately identical whether or not the address exists, so the endpoint cannot be used to enumerate accounts. Audited as `PasswordResetRequested`/`PasswordResetCompleted`/`EmailChangeRequested`/`EmailChanged`. Client routes `/forgot-password`, `/reset-password`, `/confirm-email`. **FR-AUTH-12** — opt-in 2FA (`Domain/User.TwoFactorEnabled`, migration `AddTwoFactorAuth`): enabling is a two-step email-code confirmation, disabling re-checks the account password, and `POST /api/auth/login` returns `{ twoFactorRequired, challengeToken }` instead of a JWT for a 2FA account — `POST /api/auth/2fa/verify` exchanges the emailed 6-digit code for the token (attempt-limited and expiring, `TwoFactorChallenge`), with `/2fa/resend` for a fresh code. Audited as `TwoFactorEnabled`/`TwoFactorDisabled`/`TwoFactorChallengeIssued`/`TwoFactorFailed`. **FR-AUTH-13** — `Common/Auth/StudentAccountProvisioner` turns a SIS submission (or a validated term activation) into a student login: idempotent, keyed on the SIS email, with a generated temporary password emailed only to that mailbox and `User.MustChangePassword` set (migration `AddConstraintWeightsAndMustChangePassword`). The client forces `FirstLoginPasswordChange` before any other screen; `Features/Profile/ChangePassword` clears the flag. Audited as `StudentAccountProvisioned`. Self-service registration (`POST /api/auth/register`) remains available for staff-created and legacy flows.*

***FR-AUTH-14** — a student's **Student record** card on `/profile` (students only; the other roles have no registration record). It reads from `GET /api/registration/link`, which now carries `OfficialStudentNumber` alongside the internal registration number, and shows both for what they are: the **official student number** assigned by the Admission Office is the one quoted everywhere off this system, and until it exists the card says *Not yet assigned* rather than passing the registration number off as a substitute. Read-only by construction — every value on it is set by staff — so it is label-over-value rather than disabled inputs, which only invite a student to try editing. Program and year level sit beside the number because they are what the student's enlistment list is derived from (FR-ENL-13), so the one screen answers "who am I to this system?".*

### FR-DOC — Document Submission & Requirements Checklist

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-DOC-01 | The system shall maintain a **digital requirements checklist** per new enrollee covering pertinent papers: **Form 137, birth certificate, good moral certificate** (extensible list). | ✅ |
| FR-DOC-02 | The Admission Officer shall be able to record, verify, and update the submission status of each required document per student. | ✅ |
| FR-DOC-03 | The system shall display each enrollee's completion status (complete / incomplete, per-document state) as an auditable record. | ✅ |
| FR-DOC-04 | The system shall report document submission completion rates on the administrative dashboard. | ✅ |
| FR-DOC-05 | The system shall send automated **document submission reminder** emails for incomplete checklists. | ✅ |
| FR-DOC-06 | The requirements list shall be **configurable at runtime, not hard-coded**: school personnel add, rename, reorder, and archive requirements without a code change. | ✅ |
| FR-DOC-07 | Each requirement shall be **scoped to the programs it applies to**, so an enrollee's checklist contains only the papers their chosen program actually requires. | ✅ |
| FR-DOC-08 | Each requirement shall additionally be **scoped to the student types it applies to**, so a new enrollee is asked only for the papers their high school issues (Form 138/137, good moral) and a transferee only for the papers their previous college issues (transcript, certificate of transfer). | ✅ |
| FR-DOC-09 | Requirements shall declare their **accepted submission forms** — a requirement may accept a **certificate of grades** in place of a photocopy, which the Official Transcript of Records does. | ✅ |
| FR-DOC-10 | The Admission Officer shall be able to **mark every missing paper of one student as received in one action**, dated the day it is recorded, without changing any paper already recorded. | ✅ |

*Built: `Features/Documents/Checklist` gives the **Admission Officer** (plus Registrar/School Admin) a dedicated board (`/documents`, `GET/PUT /api/documents`) — per-enrollee expandable checklist with per-paper status dropdowns, complete/incomplete filter, and audited updates (`DocumentChecklistUpdated`, FR-DOC-02/03). `Features/Documents/Reminders` (`POST /api/documents/reminders`) emails exactly the missing papers to every incomplete checklist, or one enrollee (`DocumentEmails`, FR-DOC-05). Students see their own checklist at `/documents` via the account link (FR-ENL-05). The dashboard completion-rate report (FR-DOC-04) is live on the administrative dashboard and in the document-completion report.*

*Scope (decided October 2026): **the checklist tracks papers handed over in person — nothing is uploaded.** The Admission Officer records each paper as it arrives (with who verified it and when, per row); the student *tracks* their checklist rather than submitting through it, and the student-facing wording says so. FR-DOC-01/02 are met as worded — a digital checklist the Admission Officer maintains — and this note exists so the section heading's "submission" is not read as a file upload. Upload remains a possible future slice; the per-row provenance it would need is already in place.*

*FR-DOC-06/07 built — the checklist is now **catalog-driven** (migration `AddRequirementCatalog`). The former fixed `DocumentType` enum was replaced by `Domain/AdmissionRequirement` (code, name, description, sort order, active flag) and `Domain/AdmissionRequirementProgram` (the `ProgramTrack`s it applies to); `RegistrationDocument` now carries a stable `RequirementCode` string, and the nine built-in requirements keep the old enum names so historical checklist rows still resolve. `Features/Documents/Requirements` (`GET/POST/PUT/DELETE /api/requirements`, Admission Officer + Registrar + School Admin) is the management slice — archive rather than delete, so existing checklists keep their history; audited as `RequirementCreated`/`RequirementUpdated`/`RequirementArchived`. A SIS submission seeds one checklist row per **active** requirement whose program list contains the enrollee's program (`DocumentChecklist.SeedDocuments`) — so, for example, ITP enrollees skip the health papers only HRS/HRA need. Client: the `RequirementsModal` on `/documents`.*

*FR-DOC-08/09 built (migration `AddRequirementApplicabilityAndClassStart`). `AdmissionRequirement` gained `AppliesToNewStudents`/`AppliesToTransferees`, `IsRequiredForAuthorization`, and `AcceptsCertificateOfGrades`, all editable in the `RequirementsModal`. Seeding now filters on student type as well as program, and every read path filters through `DocumentChecklist.Applicable` so a checklist seeded before the distinction existed still shows — and counts — only what applies. The built-ins were reclassified to the school's practice: **new students** are asked for the Form 138, Form 137, and good moral; **transferees** for the Official Transcript of Records and the certificate of transfer (honorable dismissal); the PSA birth certificate and the health papers are asked of both. The migration deletes the now-inapplicable historical rows rather than leaving them permanently unsubmitted. `DocumentStatus` gained `CertificateOfGrades`: a requirement offers it **instead of** `XeroxCopy` (never both), so the transcript is accepted as an original or against a certificate of grades but never as a photocopy — the server rejects the option a requirement does not offer, on both the checklist board and the Registrar's drawer, and existing "xerox copy" transcript rows were carried over to the new status.*

### FR-SIS — Digital Student Information Sheet (Registration)

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-SIS-01 | The system shall provide a **fully digital SIS registration module** replacing the paper SIS form, with a structured data-entry workflow for personal and academic details. | ✅ |
| FR-SIS-02 | SIS submission shall require terms-and-conditions acknowledgment with a captured timestamp. | ✅ |
| FR-SIS-03 | SIS fields shall enforce formatting rules (proper name capitalization, required-field validation, completeness validation) before acceptance. | ✅ |
| FR-SIS-04 | The Registrar shall manage (view, correct, confirm) registration data captured through the SIS module. | ✅ |
| FR-SIS-05 | Registration confirmation shall trigger an automated email notification to the student. | ✅ |
| FR-SIS-06 | The SIS shall capture a **structured Philippine address** (region → province → city/municipality → barangay) rather than free text. | ✅ |
| FR-SIS-07 | SIS data shall be stored in the institution's **canonical ALL-CAPS form**, matching the paper SIS and the downstream student-records system. | ✅ |
| FR-SIS-08 | The Admission Officer shall be able to record the **official student number** issued by the separate student-records system against a SEN-GEN registration. | ✅ |
| FR-SIS-09 | Every student shall carry a **year level**, derived rather than typed: a new enrollee enters at year 1, a transferee at the level their credited units earn, and a returning student at the level their **units earned** place them — falling back to the school year turning over where no academic record exists. Overridable by staff, and audited. | ✅ |
| FR-SIS-10 | Term activation shall identify a returning student by their **official student number and last name** — the number on their ID, not SEN-GEN's internal registration number. | ✅ |
| FR-SIS-11 | Term activation shall be a **two-step confirmation**: the student is shown the year level and the term they are activating into, and confirms both before the request is filed. The confirmed year level shall be kept with the request. | ✅ |
| FR-SIS-12 | The institution shall be able to **open and close term activation** system-wide between terms, controlled by the Registrar, Academic Head, School Admin, and Super Admin. | ✅ |
| FR-SIS-13 | A student shall be able to **update their own SIS details** (personal information, address, last school attended, parents and guardian) at any time, before or after the Registrar confirms it; a confirmed registration stays confirmed, and only a rejected one is locked. Program, student type, and email are not student-editable. | ✅ |
| FR-SIS-14 | ~~A registration whose **name and date of birth match another** shall be flagged to the Registrar as a possible duplicate — flagged, never refused.~~ **Withdrawn from the page (FR-SIS-18):** the *Possible duplicate* tag and drawer warning are no longer shown. The API still computes the match (excluding rejected records), so the flag can be brought back without new work. | ➖ |
| FR-SIS-15 | Opening the public SIS form shall first show a **privacy and security notice** that the visitor must acknowledge before entering any data: fill in only one's own information, use a trusted device, check the site address, use an email only the student can open (it receives the temporary password), and keep the password and registration number private, under RA 10173. | ✅ |
| FR-SIS-16 | Every change a student makes to their own SIS shall **notify the Admission Officers, Registrars and Super Admins**, naming the changed fields and linking to the record, and shall be audited with each field's value before and after. | ✅ |
| FR-SIS-17 | The **Registrar and the Admission Officer** shall be able to correct a student's SIS details; changing the email on the record, and confirming or rejecting a registration, remain the Registrar's, and an email change notifies the Admission Officers, Registrars and Super Admins. The student shall be notified of the fields staff changed, and each change audited with its old and new values. | ✅ |
| FR-SIS-18 | A **rejected registration shall leave the Registration (SIS) queue**: it is not listed under *All* or in a search. A bar on the page says how many are hidden and opens the **rejected registrations** view (also the *Rejected* filter), where the Registrar can **Restore to queue**: the registration returns to *Submitted* for review, the student can edit their SIS again and is notified, staff are notified, and the rejection and the restoration are both audited (`RegistrationRejected`, `RegistrationRestored`). The *Possible duplicate* tag and the drawer's duplicate warning are removed from the page (see FR-SIS-14). | ✅ |
| FR-SIS-19 | The Registrar shall be able to **confirm several registrations in one action**. A registration that cannot be confirmed, or that has the same name and date of birth as another, is skipped and listed with the reason. | ✅ |
| FR-SIS-20 | The Admission Officer shall be able to **validate several term activations in one action** where the year level the student confirmed matches the one their record gives. A mismatch, or an unfinished requirement that blocks the student, stays for an individual decision. | ✅ |
| FR-SIS-21 | The Admission Officer shall be able to **import official student numbers from a spreadsheet** of the student-records system. Every match is shown before anything is saved, doubtful matches are left for the officer, and a number already on file is never changed. | ✅ |

*Built: `Features/Registration` — a public, account-less digital SIS. New students/transferees self-submit the structured SIS form at `/register-sis` (anonymous `POST /api/registration`) → issued a registration number, a login account provisioned with a temporary password (FR-AUTH-13), document checklist seeded from the requirements catalog, and a confirmation email sent (FR-SIS-05); T&C acknowledgment is captured with a timestamp (`StudentRegistration.TermsAcceptedAtUtc`, FR-SIS-02). Inputs enforce required-field/completeness validation (FR-SIS-03). The Registrar views, corrects, and confirms records at `/registrations` (`Features/Registration/Manage`, FR-SIS-04). Returning students self-serve term activation (`/term-activation`), validated by the Admission Officer at `/term-activations`. Client `features/registration`. (`Features/Profile` self-service account editing remains separate account maintenance.)*

*FR-SIS-06/07: the SIS is stored **ALL-CAPS** end to end — this is how FR-AUTH-03's "proper capitalization" requirement is met for SIS data specifically, because the institution's paper SIS and downstream records system are both upper-case; the client uppercases on entry and the server normalises on save, while login accounts stay keyed on the lower-cased email so the two still match. The address is a **bundled PSGC cascading picker** (`features/registration/AddressPicker.jsx`) sourced from a local dataset — no external API call, so the SIS works on a poor connection. **FR-SIS-08**: `Features/Registration/AssignStudentNumber` (`GET /api/registration/student-number`, `POST /api/registration/{id}/student-number`, Admission Officer) — SEN-GEN issues its own registration number, and once the enrollee exists in the separate student-records system the officer records the **official** number against the registration (`StudentRegistration.OfficialStudentNumber`, migration `AddOfficialStudentNumber`); uniqueness is enforced across registrations and every assignment is audited (`StudentNumberAssigned`). Client `/assign-student-number`, defaulting to the work queue of registrations still missing a number, with a **Show** switch for *Still to number / Already numbered / All registrations* (`?status=`) so the students who already hold a number can be reviewed and corrected without hunting for them. Each row states both statuses — the SIS registration status and whether a number is on file — and the page carries whole-queue tallies (numbered / pending / total) that stand independent of the current view and search.*

*FR-SIS-09/10 built (migration `AddTransfereeEvaluationAndYearLevel`). **Year level** is `StudentRegistration.YearLevel` and the rules live in one place, `Features/Registration/YearLevelPolicy`: `ForNewRegistration` → 1 (a transferee starts there too, so an unevaluated one is never silently placed higher); `FromCreditedUnits` measures credited units against the curriculum's own per-year unit totals, so a 60-unit-a-year program and a 42-unit-a-year one are each judged on their own terms; `OnTermActivation` advances on the **school year** changing, not the semester — the 2nd semester of year 2 is still year 2. Every path is overridable by staff and every change is audited (`YearLevelAssigned`). **Refined with FR-ENL-15**: a returning student with academic history on file is now placed by the units they actually earned (`FromEarnedUnits` — the general form of the credited-units rule, since credited-from-elsewhere and passed-here units are the same currency), and only falls back to the calendar rule when there is nothing to derive from. The calendar rule alone promoted on time served, so a student who failed half of last year moved up with everyone else and was then offered a year they had not finished. The derivation is consulted only when the school year turns over, because re-deriving mid-year could *demote* a student between their first and second semester — and it remains a recommendation the Admission Officer overrides, the same standing the transferee derivation has. **Term activation** now looks the student up by `OfficialStudentNumber` first, falling back to the registration number so anyone never issued a student number is not locked out; the response echoes back whichever number identified them, and the staff queue shows the official number, the last name, and the year level the approval will settle. Validation is where a returning student's year is assigned — derived by default, `yearLevel` on the request overriding it for a repeating student or one back from a leave.*

*FR-SIS-15 built: `features/registration/SisPrivacyNotice.jsx`, mounted by the SIS form at `/register-sis`. It opens on every visit (a notice, not a stored consent: agreement to the terms is still the FR-SIS-02 checkbox), offers only *I understand, continue* or *Go back*, and ignores Esc and outside clicks. On a first visit it waits until the site-wide Terms and Privacy pop-up is agreed to (`legal/consent.js`, `CONSENT_EVENT`), so two focus-trapping dialogs are never open together. Client-only; no data is sent.*

*FR-SIS-16/17 built. One rule set for every SIS edit, `Features/Registration/SisDetails` (the public form's required fields, option lists, column limits and ALL-CAPS storage), used by `PUT /api/registration/mine` and `PUT /api/registration/{id}`. A student's edit notifies every active Admission Officer, Registrar and Super Admin (`NotificationRecipients.SisWatcherUserIdsAsync`, bell, link `/registrations?open={id}` which opens that record) with the field names only; the values go to the audit trail as `field: old -> new`, split across entries when an edit is longer than the 500-character summary. `GET`/`PUT /api/registration/{id}` and the list are open to the Admission Officer; a `status` or `email` change returns 403 unless the caller is the Registrar (or an admin): the SIS email is one of the facts that lets an account claim an unlinked record, so it stays with one office and every change of it is announced to the watchers (title *Email changed on a SIS*). Staff edits are audited as `RegistrationUpdatedByStaff` and notify the student (link `/my-registration`). Client: `SisDetailsForm.jsx` on My SIS and in the registration drawer (*Edit details*); Confirm and Reject show only to the Registrar and admins.*

*FR-SIS-13/14 built. `Features/Registration/SelfService` (`GET`/`PUT /api/registration/mine`, the student's **My SIS** page) — editable while `Submitted` or `Confirmed` (originally `Submitted` only; opened up with FR-SIS-16), audited as `RegistrationSelfCorrected`, and a name correction is carried onto the provisioned account. `Features/Registration/LikelyDuplicates` flags same name + date of birth under another record, computed when the Registrar's queue is read and never stored; since FR-SIS-18 a rejected registration is neither listed in the queue (except under the *Rejected* filter) nor counted as a match, so setting the second attempt aside clears the flag on the record that was kept. Every SIS writer now goes through one ALL-CAPS normaliser (`SisText`), which also fixed a staff correction path that had been writing Proper Case (FR-SIS-07).*

*FR-SIS-11/12 built (migration `AddTermActivationControlAndConfirmation`). **Two-step activation**: activation used to be a single submit, so a student who had been promoted — or held back — by mistake found out only from the confirmation email, when correcting it meant a trip to the Admission Office. `LookupTermActivationEndpoint` (`POST /api/registration/term-activation/lookup`, anonymous) now answers the identity check with the two facts activation actually decides: the year level they are coming back into (derived by the same `YearLevelPolicy.OnTermActivation` rule the officer's validation uses, so the number they confirm is the number the office will derive) and the term itself. The finalize call then requires `confirmed`, `yearLevel`, and `semesterId` — and that last one is checked against the **live** active term, so a form left open across a rollover cannot file into the wrong one. What the student agreed to is kept as `TermActivation.DeclaredYearLevel` and surfaced on the officer's queue **only when it disagrees with the record**, which is exactly the request worth a second look. The officer still has the final say; the student's answer is evidence, not authority.*

***Term activation switch**: `SystemSettings.TermActivationOpen` mirrors `EnlistmentOpen` (FR-ENL-08) for the public activation form. `TermActivationControlEndpoints` (`GET`/`PUT /api/registration/term-activation/control`) is held by the roles that own the enrollment cycle — **Registrar and Academic Head**, with School Admin and Super Admin reaching it through the all-roles claims transformation — and deliberately **not** by the Admission Officer, who validates the requests rather than deciding when they may be filed. Closing it refuses both the lookup and the finalize with a plain message and touches nothing already on file, so the Admission Office keeps working the queue with the window shut. Client `/term-activation-control`, which also reports what is pending and when the switch was last thrown; every change is audited.*

### FR-PRE — Pre-Enrollment (ETL Import)

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-PRE-01 | The Registrar shall be able to **import prospective student lists from `.xlsx` files** via an ETL pipeline: **Extract** from .xlsx → **Validate** field completeness and format consistency → **Transform** to target schema → **Load** with duplicate detection. | ✅ |
| FR-PRE-02 | Imported students shall be **pre-authorized** for online subject slot selection only after their SIS registration is Registrar-confirmed **and the requirements flagged as required for authorization are on file**; the remaining admission documents are tracked for follow-up rather than used as a hard gate. | ✅ |
| FR-PRE-03 | Import errors (missing fields, format issues, duplicates) shall be reported row-by-row without aborting valid rows. | ✅ |
| FR-PRE-04 | The Admission Officer shall be able to pre-authorize incoming and returning students. | ✅ |
| FR-PRE-05 | The institution shall be able to let the system **pre-authorize a student automatically** once the conditions of FR-PRE-02 are met. The setting is off by default; revoking stays manual, and a revoked student is not authorized again automatically. | ✅ |

*Built. **Pre-authorization**: `Features/PreEnrollment/PreAuthorize` (`/api/pre-authorization`, Admission Officer + Registrar/School Admin) — clears students at `/pre-authorization`; the server enforces the gate (Registrar-**confirmed** SIS, else 400 with the exact blocker), grants are audited (`StudentPreAuthorized`), idempotent, and revocable (FR-PRE-02/04). **Refinement:** a *fully* complete checklist no longer blocks clearance, but a **named subset** does. Admission papers keep arriving through the term, and holding a confirmed student out of enlistment over a pending health certificate was the exact bottleneck SEN-GEN exists to remove — yet the papers that establish a student's academic standing cannot wait. So each requirement carries `IsRequiredForAuthorization` (FR-DOC-08): a **new enrollee** needs their report card and good moral, a **transferee** their transcript and certificate of transfer, and everything else is shown as submitted/total counts for follow-up. `DocumentChecklist.MissingAuthorizationRequirements` drives both the 400 (which names each outstanding paper) and the client's Blocked/Ready state, so the button and the server agree on why. This matches the FR-CYC stage order (Registration → Document submission) and the enlistment gate in `EnlistmentEligibility`. The **identity link**: `StudentRegistration.UserId` (unique, nullable; migration `AddStudentLinkAndPreAuthorization`) — students explicitly claim their record with **three matching facts**: student number (delivered only to the SIS email), account email equal to the SIS email, and date of birth (`Features/Registration/LinkAccount`, audited `StudentAccountLinked`). There is deliberately **no auto-link at sign-up** — self-service registration never proves mailbox ownership, so linking on the email string alone would enable pre-registration account takeover (RA 10173 exposure); a full email-verification flow is the recommended future hardening. **ETL import**: `Features/PreEnrollment/Import` (`POST /api/pre-enrollment/import`, Registrar; ClosedXML) — Extract from .xlsx → Validate per row (required fields, email/date formats, enum values) → Transform (proper-cased names, issued student numbers, seeded document checklists) → Load with duplicate detection (by email and by name+birthdate, both in-file and against the DB); the row-by-row report loads valid rows even when others fail (FR-PRE-03, verified with a mixed workbook and an idempotent re-import), audited `PreEnrollmentImported`. Client `/pre-enrollment` with a downloadable .xlsx template (`GET /api/pre-enrollment/template`). Imported students flow through the same confirm → checklist → pre-authorization gate as everyone else.*

### FR-SCHED — CSP-Based Generative Scheduling Engine

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-SCHED-01 | The system shall automatically generate **conflict-free class schedules** by modeling sections, rooms, time slots, and faculty as CSP variables assigned values that satisfy all hard constraints. | ✅ |
| FR-SCHED-02 | **Hard constraints** (must never be violated): no room double-booking; no faculty double-assignment; no time-slot overlap within a student section; room capacity respected; faculty academic load limits respected. | ✅ |
| FR-SCHED-03 | **Soft constraints** (optimized, not mandatory): faculty time-slot preferences; minimized idle periods between consecutive classes; **balanced faculty load distribution consistent with STI's institutional loading guidelines**. | ✅ |
| FR-SCHED-04 | The engine shall be **curriculum-aware**: section assignments must respect prerequisite and co-requisite structures per program so that fixed-curriculum cohorts have feasible schedules. | ✅ |
| FR-SCHED-05 | Engine inputs: subject records, section configurations, faculty profiles and availability, room records (capacity/attributes), academic calendar, and system parameters (unit-load limits, allowable time slots, section capacities). | ✅ |
| FR-SCHED-06 | The Academic Head shall trigger schedule generation and review generated schedules before publishing. | ✅ |
| FR-SCHED-07 | Schedule generation shall complete within operationally practical time for STI Alaminos-scale datasets (incremental constraint evaluation and early-termination heuristics; target well under 30 seconds for typical datasets). | ✅ |
| FR-SCHED-08 | The engine is **deterministic, rule-based AI** — no machine learning / predictive models (explicit design exclusion). | ✅ |
| FR-SCHED-09 | The engine shall respect **room kind** as a hard constraint: laboratory hours may only be placed in the laboratory kind the subject requires (computer vs. kitchen), and lecture hours only in lecture rooms. | ✅ |
| FR-SCHED-10 | A **lecture–laboratory subject shall be scheduled as two separate meetings** (its lecture hours and its laboratory hours), not one contiguous block. | ✅ |
| FR-SCHED-11 | The Academic Head shall be able to **finalize** a reviewed draft (locking it against regeneration and board edits) and **reopen** it for further edits, before the Registrar publishes. | ✅ |
| FR-SCHED-12 | The engine's **soft-constraint weights and search budgets shall be tunable** by staff, not compiled in. | ✅ |
| FR-SCHED-13 | The Academic Head shall set **when the teaching day opens** — the earliest a generated class may start — without editing the period grid. | ✅ |
| FR-SCHED-14 | On the manual board, dropping a subject while the read-across **"All rooms"** view is active shall open a **room selection** prompt showing each room's availability for that exact slot, with unavailable rooms disabled and the reason stated. | ✅ |
| FR-SCHED-15 | Generation shall **replace** the target semester's timetable, never add a second one on top of it; regenerating over an **already-published** schedule shall require explicit confirmation stating what will be discarded. | ✅ |
| FR-SCHED-16 | Generation shall be able to **start a new term from the faculty load allocation alone**, deriving the sections it needs rather than requiring them to be placed by hand first. | ✅ |
| FR-SCHED-17 | The Academic Head shall be able to **reproduce a past arrangement** by entering its arrangement number, which over unchanged inputs yields the same timetable. | ✅ |

*Built: `Features/Scheduling` — `Engine/CspScheduler` (backtracking search, most-constrained-variable ordering, time- and step-budget early-termination guards), `GenerateSchedule` (AcademicHead-only) and `GetSchedule` endpoints; domain entities Subject/Section/Room/TimeSlot/FacultyProfile/ScheduleAssignment + migrations. Client `features/scheduling` — Generate page (trigger + animated progress overlay + placement summary + result table) and Review page (cohort-grouped, draft/finalized/published status), both Academic-Head routes. Hard constraints enforced in `SearchState.IsConsistent`; soft scoring in `SearchState.SoftScore`. FR-SCHED-03 complete: `SearchState.SoftScore` balances load, minimizes cohort idle-gaps, rewards right-sized room fit, and consumes **faculty time-slot preferences** (`Domain/FacultyTimePreference`, migration `AddFacultyTimePreferences`; Academic Head records windows via `Features/FacultyLoad/Preferences` and the Preferences modal on `/faculty-load`) — verified: a member's in-preferred-window ratio rose from 0.33 to 1.0 after setting windows, with zero hard-constraint violations. FR-SCHED-04 complete: generation validates the semester's offerings against `SubjectPrerequisite` edges before solving — a prerequisite placed later in the curriculum than its dependent fails with the exact sequencing reason (422), and a same-year/term prerequisite is treated as a **co-requisite** that every cohort must be offered alongside the dependent; class sections carry their curriculum (`AddClassSectionCurriculum`) so a cohort is solved against the curriculum it actually follows.*

*FR-SCHED-09/10 built (migration `AddRoomKindAndSubjectDelivery`). `Domain/RoomKind` distinguishes **LectureRoom / ComputerLaboratory / KitchenLaboratory** — the campus has exactly one computer lab and one kitchen lab against many lecture rooms, so a plain "is a lab" flag would let an ITP programming class land in the kitchen and let a pure lecture consume the one lab the campus shares. `Domain/SubjectDelivery` (LectureOnly / LaboratoryOnly / **LectureLaboratory**) drives the derived-component rule: a lecture–laboratory subject enters the CSP as **two independent meeting variables** (`ClassComponent.Lecture`, `ClassComponent.Laboratory`), each with its own hours and its own room-kind requirement, so the two halves are placed independently and never merged into one long block. Room-kind mismatch is rejected in `SearchState.IsConsistent` alongside the other hard constraints, and on the manual Schedule Board too.*

*FR-SCHED-11 built: `Features/Scheduling/Finalize` (`POST /api/scheduling/{semesterId}/finalize`, `/reopen`, Academic Head + School Admin) makes the lifecycle explicit — **Draft → Finalized → Published**. Finalizing locks the semester's draft rows against regeneration and board edits until reopened; audited as `ScheduleFinalized`/`ScheduleReopened` (migration `AddScheduleFinalization`). FR-SCHED-12 built: the soft weights (preference, idle gap, room fit, gap saturation) and the engine's wall-clock and search-step budgets live on `Domain/SystemSettings` and are edited on `/parameters` — see FR-PARAM. The `SoftConstraints` endpoint (`GET /api/scheduling/soft-constraints`) reports what the engine actually optimised against on the last run.*

*FR-SCHED-13/14 built (migration `AddRequirementApplicabilityAndClassStart`). **Class start time**: `SystemSettings.ClassDayStartMinutes` (default 07:00) is set in the Generation settings panel on `/generate-schedule` and carried by the same `soft-constraints/weights` PUT; generation builds its blocks only from allowable periods starting at or after it, so moving the day's opening never means re-cutting the period grid. Values are validated to the half hour, the panel reports how many periods the setting trims (and refuses to leave the engine with none), and the manual board starts its calendar axis at the same time so both views are read against one day. **Room selection**: the board's "All rooms" view used to refuse a drop outright. It now opens `RoomPickerModal` for the dropped day/time — every room listed, each either selectable or muted with the reason (wrong room kind for the meeting per FR-SCHED-09, or already booked in that window, quoting the class that holds it), available rooms first and smallest first so the snuggest fit leads. A faculty or cohort clash rules out every room, so it is reported instead of opening a picker where nothing could be chosen. The server re-checks all of it — the modal only spares the officer a refused drop.*

*FR-SCHED-15 built — and it was a **defect**, not an omission. Generation cleared only the semester's *unpublished* rows before writing its result, on the reasoning that published rows must never be disturbed. The consequence was the opposite of the intent: regenerating a term whose schedule had already been published left every published row in place and stacked a second complete timetable on top of it, so the board showed two classes in the same room at the same hour and every count read double. (Observed directly: 37 assignment rows against 17 sections.) Generation now clears the semester's placements **entirely** — the timetable it produces is *the* timetable — and the published rows it would destroy are what the confirmation is for. Asked without consent, the endpoint refuses with **409 + `requiresConfirmation`** and the counts at stake: how many published placements, across how many sections, and how many students hold approved seats whose class times would move. `replacePublished: true` is the caller saying yes. The client asks twice for that case — once for the ordinary heavy-run prompt, then again with the full consequence — and the second prompt is deliberately **not** behind the "Confirm heavy actions" preference, because turning off a convenience prompt is not consent to discard something already emailed to students. The result comes back as an unpublished draft and says so: the term must be published again. The run's cost (`replacedCount`, `replacedPublishedCount`) is returned to the page and written to the audit trail, so a regeneration that threw away a published timetable is traceable to whoever confirmed it.*

*FR-SCHED-16 built: `EnsureSectionsFromLoadAsync`. Section rows only ever came into existence when someone dropped a class onto the manual board, so a **freshly activated term** with a complete faculty load allocation still failed generation with "no sections are configured" and no way forward short of placing every class by hand — the term-rollover dead end. The allocation already states which subject is delivered to which cohort, which is precisely what a section is, so generation now derives the missing ones from it (idempotently, and mirroring the board's own find-or-create so the two views never build different offerings from the same allocation). **Activate → allocate → generate** now carries a term over on its own. With nothing allocated at all, the refusal says so and names the page to go to.*

### FR-FAC — Faculty Assignment & Load Management

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-FAC-01 | The system shall support assignment of faculty members to subject loads. | ✅ |
| FR-FAC-02 | The system shall provide **manual class scheduling override** capability (adjust algorithmically generated assignments) while maintaining automatic conflict detection on every override. | ✅ |
| FR-FAC-03 | Faculty load shall be validated against applicable regulatory/institutional limits at assignment time. | ✅ |
| FR-FAC-04 | The system shall continuously **monitor faculty load distribution** so the Academic Head can verify balance without manual cross-referencing, and shall surface imbalances/overloading. | ✅ |
| FR-FAC-05 | Faculty members shall have a digital interface to view their finalized assigned schedules and section enrollment counts. | ✅ |
| FR-FAC-06 | The Academic Head shall be able to **start a term’s faculty load from the same term of the previous school year**, after a preview. Existing assignments and unit ceilings are respected, and every class not copied is listed with the reason. | ✅ |

*Built: `Features/FacultyLoad` — the Academic Head allocates subject loads to faculty members per semester through the **Faculty Load Management** screen and its **Assign Load** modal. Assignment is per **class section** (student block): a row is a subject taught to a specific block (e.g. CS301 → BSCS 3-A), a (subject, class-section) pair is exclusive to one faculty member (an already-assigned row is shown with its holder and muted), and the running unit total is validated against each member's `MaxLoadUnits` ceiling at assignment time (FR-FAC-03). Class sections (course · year · section, created per semester) are managed under **Academic setup** (`Features/AcademicSetup/ClassSections`). The CSP engine additionally assigns faculty to sections automatically during generation (respecting `MaxLoadUnits`, enforced in `SearchState.IsConsistent`). FR-FAC-04 ✅ — the load-management list surfaces each member's assigned units against their ceiling with a load bar and over-ceiling indicator, and the administrative dashboard adds the distribution analysis: per-member load bars with mean-units context and Balanced / AboveAverage / BelowAverage / Overloaded / Unassigned flags, plus the exportable faculty-load report. The institution's own **Confirmation of Faculty Loading** form — per member, consolidated, and as a printable PDF — plus per-member grid schedules are produced by `Features/Reports/FacultyLoading` at `/reports/faculty-load` (FR-RPT-03), so the Academic Head signs off on the familiar instrument rather than a new one.*

*FR-FAC-02 built: `Features/Scheduling/Board` — the **Schedule Board** (`/scheduling/board`, Academic Head / School Admin) is a calendar-based, drag-and-drop timetable builder (FullCalendar). Faculty-allocated subjects are dragged from an "Assigned Subjects" pool onto a weekly grid; every placement, move, and resize runs live conflict detection (no room double-booking, no faculty double-assignment, no same-cohort overlap → 409 with a human-readable reason). Placements persist as `ScheduleAssignment`s (`IsManualOverride`), so they share the review/publish pipeline. A right-hand **Weekly Hours Tracker** shows plotted vs. required hours per subject×faculty×section (required from the new `Subject.Hours` field), and calendar blocks are colour-coded per subject. FR-FAC-05 built: `Features/Scheduling/MySchedule` — a Faculty Member opens **My schedule** (`/schedule`) to view their own read-only weekly timetable (calendar + day-by-day list with per-section seat counts); students see the same view built from their approved enlistments. Both the generated schedule and the board honour room kinds and treat a lecture–laboratory subject as two separate meetings (FR-SCHED-09/10), and a finalized semester is locked against board edits until reopened (FR-SCHED-11).*

### FR-ENL — Student Subject Enlistment

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-ENL-01 | Students shall browse **published** class schedules showing subjects, sections, times, rooms, and faculty. | ✅ |
| FR-ENL-02 | The interface shall display **real-time slot availability** per section. | ✅ |
| FR-ENL-03 | Each class section shall be capped at a **maximum of 40 slots**, enforced at the system/database level at the moment of enlistment — requests beyond capacity are automatically rejected. | ✅ |
| FR-ENL-04 | Slot selection shall be routed through an **approval workflow** (student requests a seat → Registrar approves), with slot-approval email confirmation. | ✅ |
| FR-ENL-05 | Only **pre-authorized, registered** students (account linked to a Registrar-confirmed SIS record, then cleared by the Admission Office) may enlist. | ✅ |
| FR-ENL-06 | Enlistment shall be available online 24/7 from any internet-connected device during the enlistment window — no in-person visit required. | ✅ |
| FR-ENL-07 | The system shall prevent a student from enlisting in sections with overlapping time slots. | ✅ |
| FR-ENL-08 | The institution shall be able to **open and close enlistment** system-wide between periods, without deactivating individual students. | ✅ |
| FR-ENL-09 | The institution shall be able to cap the **total subject units** a single student may hold in a term. | ✅ |
| FR-ENL-10 | A section's seat cap shall be **overridable by authorized staff** to complete a section, within the institutional ceiling, with the override recorded. | ✅ |
| FR-ENL-11 | The Registrar shall be able to **decide many slot requests in one action** — a selection, a student's whole outstanding load, or the entire pending queue — without weakening the per-request checks. | ✅ |
| FR-ENL-12 | A **transferee** shall not enlist until the Registrar has completed their credit evaluation (FR-TRAN). | ✅ |
| FR-ENL-13 | A student shall be shown **only the subjects they still need for the term** — their own program's curriculum at their own year level — not the institution's whole published catalog. | ✅ |
| FR-ENL-14 | The restriction in FR-ENL-13 shall be **enforced server-side**: a seat request for a subject outside the student's program and year level is refused, whatever the browser sent. | ✅ |
| FR-ENL-15 | The system shall keep a **per-term academic record** for each student — the verdict (passed / failed / dropped) of every subject they have sat for — maintainable by the Registrar and loadable in bulk. | ✅ |
| FR-ENL-16 | A seat request shall be **refused when a prerequisite of the subject has not been passed**, at request time and again at approval time, naming the missing subjects. | ✅ |
| FR-ENL-17 | A subject a student sat for and did not pass shall be **offered again** in the term it is next available; a subject they have passed shall not be offered again. | ✅ |
| FR-ENL-18 | The system shall show whether each student is **enrolled for the term** — every subject their plan says they owe holds an approved seat — to the Registrar, to the student, and on the Certificate of Registration. | ✅ |
| FR-ENL-19 | Staff shall be able to see, and deliberately correct, any section whose **stored seat count disagrees** with its live approved requests. | ✅ |
| FR-ENL-20 | The **Registrar shall be able to override a section's seat cap past the institutional cap** (40 by default) and past the seats of the smallest room the section meets in, for one section at a time. An override requires a stated reason, is recorded in the audit trail with the cap or room it passed, and is marked *Override* on the approvals page. Other staff who may raise a cap (Academic Head, School Admin within FR-ENL-10) stay within both limits. | ✅ |
| FR-ENL-21 | The institution shall be able to let the system **approve at once a seat request that passes every check** of FR-ENL-04. The setting is off by default; a request the checks cannot fully judge still goes to the Registrar. | ✅ |
| FR-ENL-22 | A student shall be able to **request every remaining subject of the term in one action**, with the result shown for each subject. Since FR-ENL-24 the classes asked for are the recommended ones, in the student’s preferred block where they fit. | ✅ |
| FR-ENL-23 | The institution shall be able to let the Registrar **close a term**, which records every approved subject with no result as passed, so only failures and drops are entered. The setting is off by default, and a result already on file is never changed. | ✅ |
| FR-ENL-24 | The system shall **recommend to each student the subjects to take this term** from their curriculum, with the reason for each and **one class per subject such that no two overlap**. A subject that cannot be taken yet is listed with the reason. The student may enroll in all recommended subjects at once or reserve seats one by one. | ✅ |
| FR-ENL-25 | The system shall tell each student whether they are **regular or irregular**. An irregular student is a transferee, whose subjects are set by the Registrar’s credit evaluation (FR-EVAL) and may come from different year levels and blocks; every other student is regular. | ✅ |

*Built: `Features/Enlistment` + `Domain/SlotRequest` (migration `AddEnlistment`). Students browse published-only sections with per-section seat counts and meetings at `/enlistment` (`Browse`, FR-ENL-01/02) and request seats (`RequestSlot`) — refused server-side when not linked + pre-authorized + confirmed (FR-ENL-05, via `EnlistmentEligibility`), when a live request for the section or subject already exists, when the section is full, or when times overlap the student's other requested/approved sections (FR-ENL-07, verified with a forced-overlap test). Requests route through the Registrar's queue at `/approvals` (`Approvals`, FR-ENL-04): approving consumes a seat under **optimistic concurrency** (`Section.RowVersion`) with a **database CHECK constraint** (`EnrolledCount <= Capacity`, `Capacity ≤ 40`) as the backstop — a two-thread race for the last seat was tested and exactly one approval wins (FR-ENL-03); decisions are emailed (`EnlistmentEmails`) and audited (`SlotRequested/SlotApproved/SlotRejected`). Students can cancel pending requests (`MyEnlistment`); approved classes appear on **My schedule** with live seat counts. FR-ENL-06 holds by design — the platform is a web application; 24/7 availability is a deployment property.*

*Eligibility refinement (`EnlistmentEligibility`): the gate is **linked account + Registrar-confirmed SIS + pre-authorization**. An **incomplete document checklist deliberately does not block slot selection** — admission papers keep arriving after enlistment opens, and the Admission Office tracks and follows up on the pending ones instead. This is the stage-order decision recorded in FR-CYC: Registration precedes Document submission in the cycle.*

*FR-ENL-15/16/17 built on `Domain/StudentSubjectRecord` (migration `AddStudentSubjectRecord`) and `Features/AcademicRecords`. The Registrar maintains each student's history at `/academic-records` — a per-student sheet read against their own curriculum, saved one term at a time, plus an .xlsx import for backfilling a school that adopts SEN-GEN mid-programme. `AcademicHistory` is the single reader: the prerequisite gate (`RequestSlot` and `ApprovalsEndpoints.TryApproveAsync`, audited as `PrerequisiteBlocked`), the enlistment plan's repeat and already-passed handling (`EnlistmentPlanner`), and the year-level derivation all resolve through it, so the Registrar's sheet can never show a student as having met something the gate then refuses them for. A **completed transferee evaluation's credited subjects count as history**, so a transferee credited for a prerequisite is not refused the subject it unlocks. The unique key is (student, subject, **term**), so a retake keeps both attempts: a subject counts as passed if any attempt passed, and its units are counted once.*

*FR-ENL-18/19 built. **Enrolled** is derived (`Features/Enlistment/EnrollmentCompletion`), never stored — a stored flag would have to be kept in step with every approval, drop, re-evaluation, and recorded verdict. An empty plan reads *no subjects due*, not *enrolled*. The COR (FR-RPT-06) prints the state and is now scoped to the term it certifies. The seat-count check (`Features/Enlistment/SeatCounts`, on the approvals page) surfaces mismatches rather than rewriting them, and corrects under the same optimistic concurrency as an approval.*

***Scope boundary — verdicts, not grades.** SEN-GEN records that a subject was passed, failed, or dropped. It does **not** hold a grade value, a grading scale, or any computation of academic standing; grades are issued and kept by the separate student-records system, and the Registrar enters the verdict here from that record. Everything above depends only on the pass/fail line, which is why the verdict is sufficient. This is a deliberate boundary, in the same family as tuition and assessment being out of scope (§6).*

***Fall-open rule.** Prerequisite enforcement applies only to a student who has **some** academic history on file. With an empty record every prerequisite reads as unmet, so enforcing against it would refuse every continuing student every subject that has a prerequisite — an outage, not a rule. The gate therefore falls open where there is nothing to check against and closes as soon as there is, which is the same discipline FR-ENL-13's plan filter already follows for a missing curriculum. The Academic records page reports how many students have nothing on file, because that number is what decides whether the rule is in force.*

***Three corrections (2026-11-23).*** ***Co-requisites:*** *a prerequisite edge between two subjects of the same year level and term is a co-requisite — `SubjectPrerequisite.IsCoRequisitePair`, the same definition the generator's FR-SCHED-04 check uses. FR-ENL-16 had required it to be **passed**, which refused every continuing student the dependent subject in the very term the curriculum schedules both. It is now met when passed **or** when the student holds a requested or approved seat in it this term, at request and at approval alike, and the refusal reads "taken together with X — request a seat in X first". An ordinary (earlier-term) prerequisite is still only met by passing it.* ***Curriculum pin:*** *a continuing student is held to the curriculum in force for their program in the school year they **entered** (`Features/Registration/StudentCurriculum`, via `CurriculumSchoolYear` effectivity), not whichever one is active now. Activating a revised curriculum had moved every continuing student onto it, where none of their passed subjects exist. The plan, the year-level derivation, the academic-records sheet, and new transferee evaluations all resolve through it. When no curriculum is linked to the entry year, it falls back to the active one, as before.* ***Override ceiling (FR-ENL-10):*** *the capacity override accepted anything up to a hard-coded 200. Raising a cap is now refused past `SectionCapacityCap` or past the smallest room the section meets in.*

***Fewer steps by hand (FR-ENL-21 to 23 and FR-PRE-05; 2026-12-20, migrations `AddEnrollmentAutomation` and `AddCloseTermSwitch`).*** *Three switches on the Enrollment rules card of System parameters, all **off** until turned on, so the manual process of FR-ENL-04, FR-ENL-15 and FR-PRE-02 is what a school gets unless it chooses otherwise.* ***Automatic seat approval** (FR-ENL-21): a request that passes every check is approved at once through the same code as the Registrar’s button (`ApprovalsEndpoints.TryApproveAsync`, no deciding user). It still waits for the Registrar when the class falls in OJT duty hours, when a prerequisite is missing for a student with no academic record, and when the program has no curriculum: the checks let those through for lack of anything to check against, which is not a pass.* ***Automatic pre-authorization** (FR-PRE-05): `PreAuthorizeEndpoints.GrantReadyAsync` clears a student when the SIS is confirmed, a paper is recorded or a checklist is imported, and on opening the enlistment page. A manual revoke stays until a person authorizes the student again (`StudentRegistration.PreAuthorizationRevokedAtUtc`).* ***Whole-block request** (FR-ENL-22): `POST /api/enlistment/requests/block` asks for every remaining subject in one block’s sections, each with the checks of a single request (`SeatRequests`), and reports every subject’s outcome. The block is read from the seats held this term; with none, the student chooses, starting from last term’s block.* ***Close the term** (FR-ENL-23): `/api/academic-records/close-term` records approved subjects with no result as Passed. With its switch off the card is hidden and the server refuses. It never changes a result, skips OJT subjects, and is refused while the active term is not yet in Enrollment closed.*

***Recommended subjects (FR-ENL-24/25; 2026-12-20).*** *`Features/Enlistment/Recommended`. The subjects are still the enlistment plan (FR-ENL-13), so recommending never widens what may be requested. `SubjectRecommender` adds what can be taken now: a subject whose prerequisite is not passed, that has no published class, only full classes, only overlapping ones, or that would pass the unit limit is listed with that reason instead of being refused on click. `TimetablePicker` picks one class per subject: the most subjects first, then subjects carried from an earlier year, then the preferred block. A subject of an earlier term with no result on record is named so the student can ask the Registrar. `POST /api/enlistment/requests/recommended` sends back the classes the student was shown, and each goes through the same checks and approval as a single request (FR-ENL-04, FR-ENL-21). It replaces the whole-block request, which could not serve an irregular student. `StudentStanding` is the one place that decides regular or irregular. A transferee sees no list until the evaluation is completed.*

***Bulk work for the offices (2026-12-20).*** *Each runs the checks and the code of the single action, skips what needs a person and names the reason.* ***Confirm several SIS** (FR-SIS-19): `POST /api/registration/bulk-confirm`, up to 500; a record with the same name and date of birth as another is always skipped, because nobody opens the records of a bulk run.* ***Approve several term activations** (FR-SIS-20): `POST /api/registration/term-activation/bulk-approve`, up to 200; the level the student confirmed is compared with the level approving would give (`YearLevelOnApprovalAsync`), not with the level now on the record, since a returning student confirms the next year up. Confirmation emails go through the outbox.* ***Import student numbers** (FR-SIS-21): `POST /api/registration/student-number/import` with a `preview` flag, using the checklist import’s matching (`ChecklistImportPlanner.Resolve`).* ***Mark all received** (FR-DOC-10): `POST /api/documents/registrations/{id}/receive-all`.* ***Copy last year’s load** (FR-FAC-06): `GET`/`POST /api/faculty-load/copy`, from the latest earlier school year that has a load for the same term.* ***Your work today** (FR-DASH-04): the panel reads the sidebar’s own counts (`/api/nav/badges`), plus students ready to authorize and students without a student number, so the numbers agree everywhere.*

*FR-ENL-08/09 built on `Domain/SystemSettings` (see FR-PARAM): `EnlistmentOpen` is the institution-wide switch — with it off, `RequestSlot` refuses every new request regardless of individual eligibility; `MaxEnlistmentUnitsPerStudent` (0 = no ceiling) is checked against the student's already-requested/approved units before a new seat is reserved, and the refusal names the ceiling. `MinSectionEnrollment` is advisory — under-enrolled sections are surfaced to the admin rather than blocked. FR-ENL-10 built into the approvals slice: when a section is full, a Registrar / Academic Head / School Admin may raise `Section.Capacity` (never above the institutional `SectionCapacityCap`, and the DB CHECK still holds) to let a pending request through; the override is audited as `SectionCapacityOverridden` and notifies the affected staff.*

*FR-ENL-13/14 built: `Features/Enlistment/EnlistmentPlan`. Enlistment is not a catalog. A 2nd-year ITP student browsing every published section of every program is being asked to know their own curriculum by heart, and one mis-click puts them in an HRA class that nobody catches until the Registrar reviews it. `EnlistmentPlanner.ResolveAsync` answers the question once — **their curriculum's subjects for their year level and this semester's term, minus anything a transferee was credited, plus any earlier-year subject the Registrar explicitly ruled they must still take** — and both legs of the slice work from that one answer: `Browse` narrows the section cards to it, and `RequestSlot` refuses anything outside it by name ("CS101 is not one of your subjects this term"), so a stale page or a hand-made request gets the same reply as a mis-click. A "Show every section" switch widens the browse only; it can never widen what may be requested.*

*The program match is `StudentRegistration.Program` against `Curriculum.ProgramCode` — the same convention the transferee evaluation already reads by — but resolution here is **stricter**: the evaluation falls back to any curriculum so a staff sheet is never blank, which here would be the exact bug the plan exists to prevent (quietly offering an HRA student the BSCS ladder). No match means no plan, and the page then falls **open** with a visible notice rather than blocking a student for a setup gap that is not theirs to fix. The page leads with the plan as a checklist — every subject owed, its units, how many classes are published for it, and where the student's request stands — including the line a student could otherwise never learn: a subject they owe that has **no published class yet**, which is the one thing on the page they can do nothing about.*

### FR-CYC — Enrollment Cycle Stage Control

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-CYC-01 | The active term shall carry an explicit **enrollment stage** reflecting where the institution is in the cycle: Preparation → Registration → Document submission → Subject enlistment → Enrollment closed. | ✅ |
| FR-CYC-02 | The current stage shall be **visible to every signed-in user**, so a student knows what they can do right now without asking staff. | ✅ |
| FR-CYC-03 | Only the Academic Head (and School Admin) shall advance the term to the next stage, or correct it back to an earlier one. | ✅ |
| FR-CYC-04 | Stage changes shall be recorded in the audit trail. | ✅ |
| FR-CYC-05 | The stage shall be **enforced, not only displayed**: the SIS refuses submissions in *Preparation* and *Enrollment closed*, and slot requests are accepted only in *Subject enlistment* (and only while the enlistment switch is open). | ✅ |

*Built: `Features/EnrollmentCycle` (`GET /api/enrollment-stage` for every authenticated role; `POST /api/enrollment-stage` and `POST /api/enrollment-stage/advance` for Academic Head + School Admin), backed by `Semester.EnrollmentStage` (`Domain/EnrollmentStage`, migration `AddEnrollmentStage`). The API owns the stage wording so every screen agrees. `/advance` steps exactly one place forward; the explicit set is for corrections, including stepping back. Client `features/enrollment-stage` — an **EnrollmentTicker** in the top bar shows every user the active term and its stage, and the `StageModal` is the Academic Head's control. Audited as `EnrollmentStageChanged` (FR-CYC-04).*

*FR-CYC-05: `EnrollmentCyclePolicy` is the gate the mutating slices ask. **Precedence:** the stage defines the period; the enlistment and term-activation switches are a manual pause within it — closing either closes enlistment, and the refusal names which one did. The Parameters screen states this beside the switch.*

*Note the stage **order**: **Registration comes before Document submission.** A student files the SIS first; admission papers may keep arriving afterwards and do not gate enlistment (see FR-ENL). The cycle ends at *Enrollment closed* — tuition payment is out of scope (§6).*

### FR-TERM — Term Rollover (changing terms)

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-TERM-01 | Exactly **one semester shall be active** at a time, and activating the next term shall be a single deliberate act. | ✅ |
| FR-TERM-02 | Every **work queue** shall follow the active term, so a rollover empties last term's outstanding work out of the queues instead of carrying it forward forever. | ✅ |
| FR-TERM-03 | A **search shall widen past the active term**, so a past student or a settled record can still be found and corrected. | ✅ |
| FR-TERM-04 | A student's **enlistment shall be scoped to the active term** — their requests, their approved units, and the checks made against them. | ✅ |
| FR-TERM-05 | **Bulk outbound mail** (document reminders) shall reach only the active term's enrollees. | ✅ |
| FR-TERM-06 | A newly activated term shall be schedulable from its own faculty load allocation without manual section setup (FR-SCHED-16). | ✅ |
| FR-TERM-07 | A finished term shall be **archivable**, freezing its schedule read-only while every row stays queryable for reports and history. | ✅ |

*Rollover is not a feature so much as a property the whole system has to hold, so this section records where it is enforced rather than naming one slice. `Semester.IsActive` is the single source of truth (`POST /api/semesters/{id}/active` clears every other row in the same call), and `db.GetActiveSemesterIdAsync` is the one way anything asks what "now" means.*

*A **system-wide audit** found the queues had drifted apart on this. The sidebar badges had always counted only the active term, while several of the pages those badges point at counted every term ever — so after a rollover the badge and the page disagreed, and the page was the one that was wrong. Now scoped consistently, all with the same rule (**queue follows the active term; an explicit search widens to every term**, FR-TERM-03): the registration queue and enlistment approvals already did; the **document checklist**, the **pre-authorization** queue, and the **transferee evaluation** queue now do too.*

*Three of the findings were sharper than a stale queue. **A returning student could not re-enlist**: `RequestSlot` gathered the student's live requests without a term filter, so last term's approved seats still counted — the duplicate-subject check told them they "already have" the subject they were re-enrolling in, and last term's units were charged against this term's ceiling (FR-ENL-09). **Their own page lied to them**: `MyEnlistment` listed every request they had ever made as if it were current, and summed `approvedUnits` across their entire history. **A reminder blast widened every term**: `SendReminders` swept every non-rejected registration with an unsubmitted paper, so each rollover added another cohort of people to be emailed about an enrollment that closed terms ago — a sweep is now scoped to the active term, while chasing one named enrollee is deliberate and still honoured whatever term they are in (FR-TERM-05). FR-TERM-06 was the fourth: a new term could not be scheduled at all until sections were placed by hand — see FR-SCHED-16.*

*What deliberately does **not** reset on rollover: the institutional switches and ceilings on `SystemSettings` (`EnlistmentOpen`, `TermActivationOpen`, seat cap, unit ceiling, engine budgets, soft weights). They are institutional policy, not term data — a term that changed the school's rules by starting would be the surprise. Archiving (FR-TERM-07) is the other half of the rollover: `POST /api/semesters/{id}/archive` freezes a finished term's schedule against the board, the generator, and the publisher, and refuses to archive the active one — activate the next term first.*

### FR-TRAN — Transferee Credit Evaluation

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-TRAN-01 | The Registrar shall evaluate a transferee **subject by subject** against the curriculum they are entering, marking each Credited (recording the previous school's subject and grade) or To take. | ✅ |
| FR-TRAN-02 | A completed evaluation shall set the transferee's **year level** from their credited units and open their enlistment gate; until it is completed they cannot enlist. | ✅ |
| FR-TRAN-03 | The evaluation shall be printable as a **signable record**, and correctable after sign-off without losing the decisions already made. | ✅ |

*Built: `Features/Registration/TransfereeEvaluation` (`/api/transferee-evaluations`, Registrar + Admission Officer + **Academic Head** + School Admin) and `Domain/TransfereeEvaluation` + `TransfereeEvaluationItem` (migration `AddTransfereeEvaluationAndYearLevel`). A transferee arrives carrying subjects passed somewhere else, and someone has to rule which of them count here — a ruling that settles two things at once: **which subjects are still theirs to take**, and **what year they enter at**. That is why the evaluation is a hard gate in `EnlistmentEligibility` rather than a report: before it exists there is no honest answer to what a transferee would even be enlisting in.*

*The sheet is the student's whole curriculum in curriculum order, one verdict per subject; a credited row records what it was credited **from** (subject + grade), because a credit nobody can trace back is a credit nobody can defend. Saving is incremental (`Pending → InProgress`) since a long curriculum is worked through over more than one sitting, and completing requires **every** subject to have a verdict — a sheet with gaps cannot answer the question it exists to answer. On completion `YearLevelPolicy.FromCreditedUnits` derives the year level, the Registrar may override it, and both the derivation and the assignment are kept (`RecommendedYearLevel` / `AssignedYearLevel`) so a later override never erases what the curriculum actually implied. Reopening keeps the decisions — a correction is a revision, not a fresh start — and closes the enlistment gate again until it is signed off. The curriculum is **pinned** on the evaluation, so a signed sheet is never silently re-read against a newer catalog. Audited as `TransfereeEvaluationSaved` / `Completed` / `Reopened` plus `YearLevelAssigned`; the student gets a bell notice on completion.*

*Client `/evaluate-transferee` (sidebar, badge-counted): a queue of transferees with how far each has got, and a sheet modal that rules term block by term block ("Credit all" / "All to take" for the common wholesale case), shows credited units and the derived year level moving **as the decisions are made**, and blocks Complete while anything is undecided. The student sees the evaluation as its own step on their dashboard journey, placed before enlistment exactly as document clearance is for a new enrollee, and never sees it at all if they are not a transferee.*

*Two corrections. **The slice was unreachable**: `MapTransfereeEvaluation()` and `MapProspectus()` were written but never called in `Program.cs`, so `/api/transferee-evaluations/*` and `/api/prospectus/*` answered **404** for every role — the Evaluate-transferee page, the curriculum prospectus, and the student's own "My subjects" downloads were all dead ends. Both are now mapped, and the route table is the thing to check first when a whole feature is silently absent. **Access**: the Academic Head is now on the policy and in the sidebar, because ruling on a transferee's credits is a curriculum judgement — which of this catalog's subjects they have already met — and the Academic Head is who answers for the curriculum; the sidebar badge counts for them too.*

### FR-PUB — Schedule Publishing & Distribution

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-PUB-01 | The Registrar shall publish finalized, constraint-verified schedules **before the enrollment period opens**. | ✅ |
| FR-PUB-02 | Finalized schedules shall be distributable to students and faculty **by week, by day, and by class**. | ✅ |
| FR-PUB-03 | Schedule publication shall trigger automated email notifications to affected students and faculty. | ✅ |
| FR-PUB-04 | A class changed **after** it was published shall be recorded as an **amendment** — flagged on the row, and notified to the faculty member and every student holding a seat in it. | ✅ |
| FR-PUB-05 | Only a schedule the Academic Head has **finalized** may be published, and the Registrar shall see **what a publish will do** — classes, and how many faculty and students it will notify — and confirm it before it runs. | ✅ |

*Built: `Features/Publishing` — `PublishSchedule` (Registrar/School-Admin-only `POST /api/publishing/{semesterId}/publish`) flips `ScheduleAssignment.IsPublished` for the semester's draft rows (idempotent; generation never disturbs published rows), audits `SchedulePublished`, and sends best-effort publication emails (`PublishingEmails`) to every assigned faculty member and every confirmed registrant of the semester, auditing `NotificationDispatched` on success (FR-PUB-03). `GetPublishedSchedule` (`GET /api/publishing/schedule`, any authenticated role) serves the published-only view with `day`/`cohort` filters plus distinct day/cohort pickers — the by-week / by-day / by-class distribution (FR-PUB-02) and the base for the student browse slice (FR-ENL-01). Client `features/publishing` at `/publishing`: draft-vs-published stats, confirm-to-publish, and By class / By week / By day tabs.*

*FR-PUB-05: publish answers 409 while any draft row is unfinalized; `GET /api/publishing/{semesterId}/preview` is the dry run the confirmation reads, computed by the same recipient code the publish uses so the figures agreed to are the figures that happen.*

*FR-PUB-04 built (migration `AddTransfereeEvaluationAndYearLevel`). Publishing is not a status flag — it is a promise already emailed to a faculty member and to every student holding a seat, and until now the board could move or delete a published class with **nobody being told**. Rooms flood and staff change, so the edit stays allowed; what changes is that it is no longer silent. `Features/Scheduling/Board/ScheduleAmendments` flags the row (`ScheduleAssignment.IsAmended` / `AmendedAtUtc` / `AmendedByUserId`), audits `ScheduleAmended`, and notifies the assigned faculty member plus every student with an **approved** slot request in that section — a bell notice committed in the same transaction as the edit, and a best-effort email sent after it, so a mail outage can never roll back a change the board already accepted. The notice states the move in plain terms ("moved from Monday 08:00–11:00 in Room 201 to …"). The board asks for confirmation before an edit that will reach people, marks amended classes with a dashed outline, and the certificate of registration prints the same flag. Draft rows are untouched by all of this — they were never promised to anyone.*

### FR-DASH — Semester-Aware Administrative Dashboard

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-DASH-01 | The dashboard shall automatically filter all displayed metrics to the **active (or selected) semester**. | ✅ |
| FR-DASH-02 | The dashboard shall show real-time: enrollment and enlistment statistics (counts by section), room utilization analysis, faculty academic load reports, document submission completion rates, and pre-enrollment application volume. | ✅ |
| FR-DASH-03 | The dashboard shall expose the constraints/preferences that influenced scheduling assignment decisions (scheduling transparency). | ✅ |
| FR-DASH-04 | Each staff dashboard shall list **the work waiting for the signed-in role** in one place, with the count of each queue and a direct link to it. | ✅ |

*Built: `Features/Dashboard` — `GET /api/dashboard/metrics` (staff roles) returns live metrics scoped to the active semester by default and re-scoped by an explicit `semesterId` (FR-DASH-01, verified across two semesters): registration/application volume and status funnel, document completion rate (FR-DOC-04), pre-authorization counts, enlistment statistics with per-section seat counts and fill %, room utilization (hours per week against the Mon–Fri 07:00–18:00 board window), and per-faculty load vs. ceiling with imbalance/overload flags (FR-FAC-04). `GET /api/dashboard/scheduling-transparency` (FR-DASH-03) exposes per-assignment provenance (CSP engine vs. manual override, draft vs. published) plus the engine's hard constraints and soft factors. Client `features/dashboard` is fully live and role-differentiated: staff see the metric panels with a semester selector; students see a live enrollment-journey stepper (link → documents → clearance → enlistment); faculty see their teaching-week summary.*

*Deep-dive analytics split out into `Features/Analytics/RoomUtilization` (`GET /api/analytics/room-utilization`, Registrar + Academic Head + School Admin, with an `/export` .xlsx twin) — institution-wide classroom usage that ranks rooms by utilised hours against the teaching window and flags critically underutilised rooms, so the Academic Head can justify room reallocation. Client `/analytics/room-utilization`.*

### FR-PARAM — System Parameters

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-PARAM-01 | The School Admin shall maintain the institutional scheduling and enrollment parameters named in FR-SCHED-05 — **unit-load limits, allowable time slots, and section capacities** — from a screen, without a code or database change. | ✅ |
| FR-PARAM-02 | Lowering a parameter shall never silently rewrite existing records; conflicts shall be **reported** to the admin instead. | ✅ |
| FR-PARAM-03 | Parameter changes shall be recorded in the audit trail. | ✅ |

*Built: `Features/SystemParameters` (`/api/parameters`, School Admin) over the singleton `Domain/SystemSettings` (migrations `SystemParametersDomainMigrate`, `AddConstraintWeightsAndMustChangePassword`, `AddTimeSlotIsAllowable`, `AddEnrollmentAndEngineParameters`). The screen at `/parameters` tunes four families:*

- ***Enlistment governance*** — `SectionCapacityCap` (the institutional seat ceiling, default 40, FR-ENL-03), `EnlistmentOpen`, `MaxEnlistmentUnitsPerStudent`, `MinSectionEnrollment`.
- ***Allowable time slots*** — create/update/delete `TimeSlot` rows and mark them allowable, defining the grid the CSP engine and the Schedule Board may place classes into.
- ***Faculty unit-load limits*** — per-member `FacultyProfile.MaxLoadUnits` ceilings, editable in place.
- ***Engine tuning*** — the soft-constraint weights (preference / idle gap / room fit, plus gap saturation hours) and the generation budgets (`ScheduleTimeBudgetSeconds`, `ScheduleMaxStepsThousands`) that bound one CSP run (FR-SCHED-07/12).

*FR-PARAM-02 holds by construction: lowering the seat cap cannot drop a section below its `EnrolledCount` without violating the `CK_Sections_EnrolledCount` constraint, so sections already above a lowered cap are **listed back to the admin** rather than changed. Values that belong to an individual record stay on that record — a section's own seat count on `Section.Capacity`, a member's ceiling on `FacultyProfile.MaxLoadUnits` — and only institutional defaults live in the singleton. Audited as `SystemParametersUpdated`, `SectionCapacityCapChanged`, `TimeSlotSaved`, `FacultyLoadLimitChanged`, `SoftConstraintWeightsChanged` (FR-PARAM-03).*

### FR-NOTIF — Automated Notifications

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-NOTIF-01 | The system shall dispatch automated emails for at least these lifecycle events: **document submission reminders, registration confirmations, slot approvals, schedule publication / schedule milestones**. | ✅ |
| FR-NOTIF-02 | Notification dispatches shall be logged (see FR-AUD). | ✅ |
| FR-NOTIF-03 | Signed-in users shall additionally receive **in-app notices** on a notification bell, readable and dismissible without leaving the system. | ✅ |
| FR-NOTIF-04 | The navigation shall surface **outstanding-work counts** per role (unread notices, pending approvals, registrations awaiting confirmation, term activations awaiting validation), scoped to the active term. | ✅ |

*Built: the email subsystem — `Common/Notifications` `IEmailSender`/`SmtpEmailSender` (Gmail SMTP; config in appsettings, password in user-secrets) with a logging fallback. All four required lifecycle events are wired: **registration + term-activation confirmations** (`Features/Registration/RegistrationEmails`), **document-submission reminders** (`Features/Documents/DocumentEmails`), **slot approval/rejection notices** (`Features/Enlistment/EnlistmentEmails`), and **schedule-publication notices** to faculty and confirmed students (`Features/Publishing/PublishingEmails`); account-lifecycle mail (temporary passwords, password reset, email confirmation, 2FA codes, survey invitations) lives in `Features/Auth/AccountEmails`. Every successful dispatch is logged as `AuditAction.NotificationDispatched` (FR-NOTIF-02); sends are best-effort after the underlying action commits, so a mail failure never loses data.*

*FR-NOTIF-03 built: `Domain/Notification` + `NotificationKind` (migration `AddNotifications`) and the `Notifier` service that mutation slices call alongside their email. `Features/Notifications` (`GET /api/notifications`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all`, any authenticated user — each user reads only their own rows). In-app notices **complement, never replace** the emails: mail also reaches account-less registrants, while these rows exist only for signed-in users. `Common/Notifications/NotificationRecipients` resolves the staff who should hear about an event (e.g. every Registrar for a capacity override). Client `features/notifications` — the `NotificationsBell` in the top bar plus a full `/notifications` page. FR-NOTIF-04 built: `Features/Navigation` (`GET /api/nav/badges`) returns the four counts, each **role-scoped** so a role only gets a number for a function it can actually open, and each filtered to the active semester so a past term's backlog never leaks into the new one. Client `features/shell/useNavBadges.js` renders them in the sidebar.*

### FR-RPT — Reports & Analytics

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-RPT-01 | The system shall produce: validated registration reports, enlistment results, faculty load summaries, room utilization reports, and document checklist completion reports. | ✅ |
| FR-RPT-02 | Reports shall be semester-scoped and exportable for institutional planning. | ✅ |
| FR-RPT-03 | The system shall reproduce the institution's existing paper instruments — the **Confirmation of Faculty Loading** form (per faculty and consolidated) and the **class scheduling grid/matrix** — as printable documents. | ✅ |
| FR-RPT-04 | The system shall export a **whole-semester data bundle** and a **system parameters / master-data bundle** as single workbooks. | ✅ |
| FR-RPT-05 | Report pages shall refresh **live** when the underlying data changes, without a manual reload. | ✅ |
| FR-RPT-06 | The system shall produce **printable subject listings** as PDFs: the curriculum prospectus for a year level, a transferee's credit-evaluation sheet, and a student's certificate of registration. | ✅ |

*Built: `Features/Reports` (`/api/reports/*`, Registrar + Academic Head + School Admin) — all five required reports (validated registrations, enlistment results, faculty load summary, room utilization, document completion), each semester-scoped (default active, selectable) and delivered as JSON or as a ClosedXML **.xlsx export** via `?format=xlsx` (FR-RPT-02). Client `features/reports` at `/reports`: report switcher, semester selector, inline table, per-row actions, and one-click Excel export.*

*FR-RPT-03 built: `Features/Reports/FacultyLoading` mirrors the institution's own **CONF_FACLTY_LOADNG** instrument — `faculty-loading` (list), `faculty-loading/{id}` (one member's loading), `faculty-loading/consolidated` (all members), `faculty-loading/bulk`, plus **PDF** renderings (`consolidated.pdf`, `{id}/pdf`) and `{id}/schedule-grid` for the individual grid. `Features/Reports/RoomGrid` (`GET /api/reports/room-grid-schedule`) renders the **class scheduling grid/matrix** by room. Client `/reports/faculty-load`. FR-RPT-04 built: `Features/Reports/SemesterExport` (`GET /api/reports/semester-export`) bundles a whole term into one workbook, and `Features/Reports/SystemExport` (`GET /api/reports/system-export`, School Admin) exports the setup master data and parameters; audited as `SemesterExported` / `SystemParametersExported`. FR-RPT-05 built: `Features/Reports/Live/ReportsHub` — a **SignalR** hub at `/hubs/reports`; mutation endpoints inject `ReportsBroadcaster` and push a lightweight `reportsChanged` signal, and the open report refetches itself. The broadcaster is deliberately fire-and-forget and never throws, so live refresh can never fail a committed write.*

*FR-RPT-06 built: `Features/Reports/Prospectus` (`/api/prospectus/*`, QuestPDF) — three documents answering "what subjects does this person take?" at three scopes. The **curriculum prospectus** (`curriculum.pdf?curriculumId=&yearLevel=`) prints a year level's subjects term by term with units, the lecture/laboratory split, prerequisites, and running totals; omit `yearLevel` for the whole ladder. The **transferee evaluation sheet** (`students/{id}/evaluation.pdf`) prints the credit ruling as a signable record — credited subjects with what they were credited *from*, the remaining load, the assigned year level, and Evaluated-by/Conforme blocks. The **certificate of registration** (`students/{id}/registration-form.pdf`) prints the subjects a student holds an approved seat in, with day/time/room/faculty and total units; a class amended after publication is flagged on it, so a printed copy carries the same warning the screen does. Students reach their own two at `/api/prospectus/me/*` — resolved from the signed-in account rather than an id, so there is no id to tamper with — and an evaluated transferee's curriculum copy comes back with their credited subjects shaded and marked. Client: `/prospectus` (staff) and `/my-subjects` (student); downloads go through a blob fetch because every route is bearer-authenticated.*

### FR-AUD — Audit Trail

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-AUD-01 | The system shall keep accountability logs (audit trail entries) for security- and data-relevant actions: registrations, checklist changes, slot requests/approvals, schedule generation/overrides/publication, user management actions, and notification dispatches. | ✅ |

*Built: the audit-trail mechanism is complete and every mutating action that currently exists writes to it. Server — `Domain/AuditEntry` + `AuditAction` enum (persisted as string, so the member names are the stable contract — appended, never renumbered), `Common/Auditing/AuditLog` (resolves the actor from the request, staged in the same transaction as the action it records; `RecordAnonymous` covers the account-less public flows), `AuditEntries` table via `AddAuditTrail` migration, and a School-Admin-only read slice `Features/Audit/GetAuditTrail` (GET `/api/audit`, newest-first, action filter). Client — `features/audit` accountability table with action filter and refresh, wired at `/audit`.*

*The trail now spans **64 action categories**, grouped as: authentication and account lifecycle (registration, login success/failure, profile, password change, password reset, email change, 2FA enable/disable/challenge/failure, student account provisioning); SIS and enrollment (student registered, registration confirmed, term activation requested/validated, student number assigned, account linked, pre-authorized, pre-enrollment imported); admission requirements (created/updated/archived) and checklist changes; academic setup and curriculum (school year, semester, building, room, class section, curriculum, subject, plus archive/restore for subjects, curricula, and schedules); faculty load and preferences; scheduling (generated, generation failed, overridden, finalized, reopened, published); enlistment (slot requested/approved/rejected, section capacity overridden); enrollment-cycle stage changes; system parameters (capacity cap, time slots, load limits, soft-constraint weights, parameters updated); exports (semester, system parameters); notification dispatches; the rating survey (invitations sent, response submitted); and bug reports and feedback (submitted, updated).*

### FR-EVAL — ISO/IEC 25010 Rating Survey (research instrument)

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-EVAL-01 | The system shall dispatch the **ISO/IEC 25010 evaluation questionnaire** to selected respondents by email, each with a unique single-use link. | ✅ |
| FR-EVAL-02 | Respondents shall answer **without signing in**, on a 5-point Likert scale across the ISO 25010 characteristics, in **English and Filipino**. | ✅ |
| FR-EVAL-03 | Each invitation shall be answerable **exactly once**, and results shall be aggregated into weighted means for the study. | ✅ |
| FR-EVAL-04 | Dispatch and results shall be restricted to the **Super Admin** — they are research data, not institutional operations. | ✅ |

*Built: `Features/Survey` (migration `AddRatingSurvey`). `Domain/SurveyInvitation` stores only a **hash** of the opaque link token; `Domain/SurveyResponse` stores the submitted ratings as JSON. The public taker is `GET/POST /api/survey/{token}` (`AllowAnonymous`) — the token in the URL is the identity, so respondents need no account; a completed invitation returns 409 on a second submission (FR-EVAL-03), and the server keeps only known question keys so a tampered payload cannot store junk. `SurveyContent` holds the fixed **bilingual (English/Filipino)** instrument — the ISO 25010 characteristics, their hints, and the 1–5 scale — served to both the taker and the results view so the two can never drift. The admin side is `/api/admin/survey/*` (**Super Admin only**, FR-EVAL-04): send invitations, list them, and read aggregated results. Audited as `SurveyInvitationsSent` / `SurveyResponseSubmitted`. Client: public `/survey/:token` and `/survey-admin`.*

*This module exists to collect the §8 evaluation data (45 respondents, weighted-mean interpretation) inside the system under test, rather than on paper or a third-party form.*

### FR-FDBK: Bug Reports and Feedback

| ID | Requirement | Status |
|----|-------------|:------:|
| FR-FDBK-01 | Every signed-in user, in any role, shall be able to report a problem, suggest an improvement, or send other feedback from within the system, with a title, a description, the page it concerns, and (for a problem) its impact: minor, major, or blocking. | ✅ |
| FR-FDBK-02 | A report may carry one optional screenshot (JPEG, PNG, or WebP, at most 3 MB). The file type shall be checked from its content, not from the name or the type the browser claims. | ✅ |
| FR-FDBK-03 | The system shall thank the reporter on submission, on screen, by an in-app notice, and by email, and give a reference number (`FB-` followed by 8 characters) for following the report. | ✅ |
| FR-FDBK-04 | The School Admin and Super Admin shall be notified of each new report and shall triage reports by status (New, In review, In progress, Resolved, Closed), with a reply to the reporter and an internal note that the reporter never sees. Closing a report shall require a reply explaining why. | ✅ |
| FR-FDBK-05 | The reporter shall be notified in the app of every status change or new reply, and shall be emailed when the report is Resolved or Closed. Reporters shall see their own reports, statuses, and replies, and no one else's. | ✅ |
| FR-FDBK-06 | To prevent flooding, a user shall be limited to 10 reports per hour. Concurrent edits by two administrators shall be detected, and the later save refused, rather than silently overwritten. | ✅ |

*Built: `Features/Feedback` (migration `AddFeedbackReports`). `Domain/FeedbackReport` stores the report with a snapshot of the reporter's name, email, and role at the time of sending, and a `RowVersion` for optimistic concurrency; the screenshot lives one-to-one in `Domain/FeedbackScreenshot` so lists never load image bytes. Reporter side: `POST /api/feedback` (multipart), `GET /api/feedback/mine`, and `GET /api/feedback/{id}/screenshot` (the reporter or a triage admin only, served with `nosniff`). Triage side: `/api/admin/feedback` list, detail, and `PUT {id}` (**School Admin and Super Admin**). Emails go through the shared outbox (`FeedbackEmails`: thank-you on submission; outcome on Resolved or Closed); in-app notices use `NotificationKind.Feedback`; the nav badge counts New reports. Audited as `FeedbackSubmitted` / `FeedbackUpdated`. Client: `/feedback` ("Report a problem", all signed-in users, also opened from the user menu with the current page filled in) and `/feedback-admin` ("Bug reports & feedback").*

*This module is not one of the modules named in Chapter I. It was added during development so that users can report problems and suggest improvements directly, and are kept informed until their report is closed.*

---

## 4. Non-Functional Requirements (ISO/IEC 25010:2023)

The system will be evaluated by 45 purposively sampled respondents (30 students, 10 faculty, 5 administrative staff) using a bilingual (English/Filipino) 5-point Likert ISO 25010 questionnaire covering **eight characteristics**: Functional Suitability, Performance Efficiency, Compatibility, Usability, Reliability, Security, Maintainability, and Portability (the same eight the built-in survey asks, `Features/Survey/SurveyContent.cs`). **Target: overall weighted mean ≥ 4.00 ("Very Good")**, the empirically established threshold for sustainable adoption.

*ISO/IEC 25010:2023 renames Usability to **Interaction capability** and Portability to **Flexibility**, and adds **Safety**. This document keeps the names the survey uses. Safety does not apply to an enrollment and scheduling system beyond the data-protection duties in NFR-7.*

*The full requirement-by-requirement breakdown, with targets, evidence, the tests that verify each point, the operational requirements, and the open items, is in **`Non-Functional.md`**. This section is the summary.*

**Per-point status uses the same legend:** ✅ Done · 🟡 Partial · ⬜ Planned.

### NFR-1 Functional Suitability
- ✅ Generated schedules must have **zero hard-constraint violations** (100% hard-constraint satisfaction; benchmark systems fulfill ~78% of soft constraints). Enforced by construction: `SearchState.IsConsistent` rejects any assignment that would double-book a room or a faculty member, overlap a cohort, overfill a room, or use the wrong room kind; faculty load ceilings are checked on the allocation before the search; the manual board runs the same checks on every edit. Verified by `CspSchedulerHardConstraintTests`.
- ✅ Automated outputs (schedules, enrollment confirmations, capacity counts) must be accurate. Schedule output is accurate, confirmation emails are sent, and enlistment capacity counts are transactional (`EnrolledCount` under optimistic concurrency + DB CHECK).
- ✅ Enlistment offers and allows only the subjects a student owes. One planner (`EnlistmentPlanner`) serves both the page and the request, and prerequisites are re-checked at request and at approval; year level and "enrolled for the term" are derived on read, so they are never stale.
- ✅ Printed outputs reproduce the school's own instruments: Confirmation of Faculty Loading, scheduling grid, prospectus, transferee evaluation, and certificate of registration (`ReportFidelityTests`, `ReportSmokeTests`).

### NFR-2 Performance Efficiency
- ✅ Schedule generation completes in practical time for STI Alaminos-scale data (dozens of sections; benchmark: comparable engines flagged when generation exceeded 30 s). Most-constrained-variable ordering plus **wall-clock and search-step budgets** bound the search. Both budgets are staff-tunable in system parameters (default 20 s), so the operational ceiling is a configuration decision rather than a code constant. The engine is deterministic (`CspSchedulerReproducibilityTests`).
- ✅ Lists stay fast as records grow. Server-side filtering, sorting, and paging on the large queues; read-only `AsNoTracking` queries; 34 indexes declared in `AppDbContext`.
- ✅ Bulk email never blocks the user. Reminders and publish notices are written to an **outbox** in the same transaction and sent by a background dispatcher in batches of 25.
- ✅ Report pages refresh live (SignalR `/hubs/reports`) instead of polling. Staff pages hear about every change and a student's only about their own notices; changes within half a second are sent as one, and a page refetches at most every 5 seconds (the dashboard 10), or on return to a tab that was in the background (2026-12-20).
- ✅ Measured with 3,000 students, 16,800 seat requests and 121,000 audit entries: the lists, the sidebar counts and the enlistment page answer within about 150 ms, the dashboard in about 400 ms. The first Excel export after a start no longer reads every installed font (`WorkbookFonts`), and JSON is compressed.
- ✅ A lost connection or a restarting server keeps the session and retries (`AuthContext`), and a page that cannot load after a new version is published reloads once by itself (`lazyPage`).
- ✅ Typed work is not lost by accident (2026-12-20, 2.1): dialogs and long forms ask before closing, leaving or reloading with something unsaved (`useUnsaved`), only the dialog on top answers Escape (`useModalFocus`), and rows that open a record work from the keyboard (`rowProps`).
- ✅ Each queued email is recorded as sent before the next one goes out, so a restart cannot send it twice. Its message is cleared once delivered; the row stays for the outbox page.
- 🟡 The system remains responsive under concurrent multi-user access during peak enrollment periods. The design supports it (paging, background mail, row-version concurrency, rate limits sized for a campus lab behind one address), but formal load testing is still to be run.
- ✅ Real-time capacity counts must be consistent under concurrent enlistment (transactional enforcement of the 40-slot cap). Optimistic concurrency (`Section.RowVersion`) + DB CHECK constraint; a concurrent-approval race test confirms exactly one approval wins the last seat.

### NFR-3 Usability (Interaction capability)
- ✅ Role-differentiated interfaces tailored to each user type's functional needs. RBAC-filtered navigation (`features/shell/nav.js`) shows each role only its functions, and the server enforces the same boundaries.
- ✅ Student-facing modules optimized for minimal cognitive load and intuitive navigation. Auth, shell, live journey dashboard, document checklist, enlistment (opens on the student's own plan, with availability badges and one-click requests), and My subjects are all built to this standard; no student placeholder pages remain.
- ✅ Mobile-responsive web interface (accessible via web and mobile browsers). Responsive shell with off-canvas sidebar and mobile breakpoints across the feature stylesheets.
- ✅ Users can find and understand functions without training:
  - a top-bar **search** over everything the signed-in role may open;
  - per-item descriptions carried in the nav config;
  - an **enrollment-stage ticker** telling every user where the term stands;
  - role-scoped **badges** for outstanding work;
  - a `/help` "how SEN-GEN works" page;
  - a `/settings` page for theme, density, text size, accent color, and sidebar.

  Shared **table controls** give every list the same behaviour (click a header to sort ascending, click it again to flip between ascending and descending; type to filter; page at a chosen page size), so a screen learned once is every screen learned. They are applied across about 25 screens. The large queues page on the server (`useServerTable`); the rest use `useTableControls`. Three views take **filtering and sorting but not paging**, on purpose: the schedule tables, the class-section cards, and the curriculum catalog are *grouped* (one card per block, per course, per year). Their grouping is the information (a curriculum's order is the sequence a student takes it in), so paging would cut a timetable or a ladder in half rather than making it readable. A column sorts by **what it shows**. A name sorts as displayed (first name, then surname). The checklist counts ("2/4", "Waiting on 1", Complete or Incomplete, last received) count only the papers that apply to the student's program and type. Those few columns are sorted in memory on the server and then paged (`ChecklistOrdering`). Status labels sort alphabetically, and day columns sort by weekday. The exceptions are the term status (Active, Inactive, Archived) and the schedule status (Override, Published, Draft), which keep their lifecycle order.
- ✅ User errors are prevented or reversible. Inline validation with plain messages; confirmation before outward-facing or heavy actions (publish, regenerate over a published schedule, editing a published class); archive instead of delete; Reopen for finalized schedules and evaluations; every API error is a ProblemDetails body with a readable message and, for unexpected errors, a reference to quote.
- ✅ The evaluation survey is fully bilingual (English and Filipino).
- 🟡 Accessible by keyboard and screen reader (WCAG 2.1 AA as the reference). Semantic headings and tables, labelled controls, and ARIA labels, pressed states, and alert/status roles are in place; no formal WCAG audit has been run yet.

### NFR-4 Reliability
- ✅ Data integrity through transactional database operations. EF Core `SaveChanges` unit-of-work throughout, with each action and its audit entry committed together. Invalid states are blocked in the database itself: CHECK constraints (seat count ≤ capacity; the institutional seat cap within range), 22 unique indexes (for example one official student number per student, one login per SIS record, one program head per program), and row-version concurrency on sections (`DatabaseConstraintTests`).
- ✅ Failures are contained. A mail outage never rolls back an action: mail is sent after commit, and outbox mail retries with exponential backoff (1, 2, 4, 8 min; up to 5 attempts) before being marked failed and retryable from `/outbox`. The live-refresh broadcaster never throws. A global exception handler confines an unexpected error to one request.
- 🟡 Reliable availability during peak enrollment periods (IIS-hosted application layer). Hosting, deployment, and monitoring are defined in `deploy/deploymentplan.md`: SmarterASP.NET IIS + SQL Server, anonymous `/health/live` and `/health` probes for a 5-minute uptime monitor, and no deploys during enrollment week. Uptime under real enrollment traffic has not yet been observed.
- 🟡 Recoverable after a failure or bad deploy. Backups before every deploy, weekly, daily in enrollment week, and at term end, kept off the server; rollback procedure in `deploy/deploymentplan.md` §8–9. The pre-go-live restore test has not yet been recorded.
- ✅ ETL import must not corrupt or duplicate records (duplicate detection on load). Duplicates are detected by email and by name+birthdate (in-file and against the DB); a re-import of the same workbook was verified to load nothing twice.

### NFR-5 Maintainability
- ✅ Modular, component-based architecture: ASP.NET Core dependency injection; React component hierarchy; **vertical slices per feature** so features can be built, tested, and accepted independently (FDD). Established: `Features/*` slices server-side, `src/features/*` client-side. Shared rules live once (`PasswordPolicy`, `YearLevelPolicy`, `EnrollmentCyclePolicy`, `EnlistmentEligibility`, `DocumentChecklist`, `AcademicHistory`, `SisText`).
- ✅ EF Core code-first migrations keep schema consistent and evolvable. **43 code-first migrations** track every schema change to date (auth, scheduling, academic setup, curriculum, class sections, faculty load, subject hours, audit, registration, enlistment, notifications, archiving, enrollment stage, room kinds and subject delivery, schedule finalization, official student numbers, requirement catalog, constraint weights, time-slot allowability, enrollment and engine parameters, two-factor auth, rating survey and collection control, requirement applicability and class start, transferee evaluation and year level, term-activation control, seat drop, student subject records, checklist provenance and schedule concurrency, login lockout, email outbox and reminder interval, institution name, report-fidelity fields). They are applied on start, with a SQL script available for manual migration (`deploy/make-migrate-sql.ps1`).
- ✅ Behaviour that varies by institution is **data, not code**. The requirements checklist, the teaching time grid, seat caps, unit ceilings, faculty load limits, the engine's soft weights and budgets, the class-day start, the institution name, the lab credit factor, and program heads are all editable rows rather than constants. A policy change is a screen edit, not a redeployment.
- ✅ Testable and analysable. About **117 test methods** across 35 test files cover the engine, domain rules, security, the outbox, and integration against a real SQL Server database. Each API call writes a structured log line (method, path, status, duration, user, trace id); the audit trail records 64+ action types; Swagger/OpenAPI is available in development.

### NFR-6 Portability (Flexibility)
- ✅ Cross-platform runtime (ASP.NET Core, .NET 10) and component-based front-end (React) working across diverse device and browser configurations. Currently targeted at Windows/IIS shared hosting with SQL Server.
- ✅ Installable by school IT from a written procedure. `deploy/publish-smarterasp.ps1` builds a single `publish.zip`; Visual Studio publish profiles; a deployment plan with a go-live checklist and smoke tests. Environment specifics live in `appsettings.Production.json`, kept out of git.
- ✅ No external runtime dependencies. Fonts, icons, and the PSGC address dataset are bundled; the only outbound service is SMTP email.

### NFR-7 Security & Compliance (cross-cutting)
- ✅ **RA 10173 (Data Privacy Act of 2012)**: secure handling of student and faculty personal data; passwords hashed; least-privilege RBAC; audit trail. Terms and privacy consent are timestamped on account and SIS; passwords are salted hashes (Identity `PasswordHasher`); least-privilege RBAC on every endpoint; the audit trail (FR-AUD) records every listed action category in the same transaction as the action.
- ✅ Authentication middleware at the application layer; role-based middleware validation on every request. JWT authentication (issuer, audience, lifetime, and signature validated; 480-minute lifetime; production refuses a missing or weak key) + `RequireRole` authorization applied across all slices (FR-AUTH-08). Verified by `AuthorizationSweepTests`, `EndpointGateTests`, and `JwtKeyGuardTests`.
- ✅ Brute-force and abuse resistance:
  - passwords need at least 8 characters with letters and digits;
  - an account locks for 15 minutes after 5 failed sign-ins (`LoginThrottle`);
  - a per-IP limit of **20/min** applies to login, 2FA, and forgot/reset password;
  - a per-IP limit of **30/min** applies to registration, the public SIS, term-activation lookup and request, email change, and survey submission (429 when exceeded).
- ✅ Account-takeover resistance on the public, account-less flows. Account linking requires **three matching facts**, and there is deliberately no auto-link at sign-up. Every one-time credential (password reset, email confirmation, 2FA code, survey link) is stored **hashed**, single-use, and expiring. Forgot-password answers identically for known and unknown addresses, so it cannot enumerate accounts. Provisioned student passwords are temporary and server-gated until changed at first sign-in. Opt-in 2FA (6-digit emailed code, 10 minutes, 5 attempts) is available for any account.
- ✅ Browser and transport hardening. HTTPS redirection, plus security headers on every response:
  - a Content-Security-Policy with no external sources and `frame-ancestors 'none'`;
  - `X-Frame-Options: DENY`;
  - `X-Content-Type-Options: nosniff`;
  - `Referrer-Policy: strict-origin-when-cross-origin`;
  - a restrictive `Permissions-Policy`.

  Errors never expose internals, and CSV export defuses formula injection.
- ✅ No financial data is stored in the system (out of scope). Holds by design, as does data minimisation: no uploaded documents and no grades (only passed / failed / dropped verdicts).

### NFR-8 Compatibility
- ✅ Co-exists with the school's student-records system. The official student number is recorded from it, SEN-GEN keeps subject verdicts rather than grades, and SIS data is stored in ALL CAPS to match it.
- ✅ Interoperates with the tools the school already uses:
  - **.xlsx** import and export (ClosedXML);
  - **PDF** official forms (QuestPDF);
  - a survey **CSV** with a byte-order mark, so Filipino text opens correctly in Excel;
  - standard **SMTP** email.

  Timestamps are stored in UTC and shown in Philippine time (`InstitutionClock`).

---

## 5. Data Requirements (core entities)

Derived from the paper's data inputs and document analysis (SIS, Room Utilization Report, Class Scheduling Grid/Matrix, Confirmation of Faculty Loading, Student Master List, Registration records, Subjects & Units records):

- **User** (role, credentials, status, forced-password-change flag, two-factor state)
- **Student profile / SIS registration record** (structured PSGC address, T&C acknowledgment timestamp, SEN-GEN registration number, official student number, pre-authorization, linked account)
- **Admission requirement** (code, name, sort order, active flag) + **requirement × program** scoping
- **Registration document / submission status** (checklist row per student per requirement code)
- **Term activation** (returning student's request to join a term; pending → validated)
- **Subject / Course** (units, weekly contact hours, program, curriculum, term/year level, prerequisites/co-requisites, **delivery mode**: lecture / laboratory / lecture–laboratory)
- **Class section / student block** (program/course, year level, section, curriculum, per semester — the cohort a curriculum's subjects are delivered to)
- **Section** (subject, capacity ≤ institutional cap, enrolled count, row version, semester)
- **Faculty profile** (load limits, availability/time preferences)
- **Faculty load assignment** (faculty × subject × class section × semester; a subject-for-a-class is exclusive to one faculty)
- **Room** (capacity, **room kind**: lecture room / computer laboratory / kitchen laboratory)
- **Building** (groups teaching rooms)
- **Academic calendar / School year / Semester** (active-term awareness, **enrollment stage**)
- **Time slot** (the allowable teaching grid)
- **Schedule assignment** (section × **class component** × room × time slot × faculty; manual-override, finalized, and published flags)
- **Slot request / Enlistment transaction** (status: requested → approved/rejected)
- **Notification** (in-app notice per user) and **notification dispatch log**, **Audit trail entry**
- **System parameters** (singleton: unit-load limits, allowable time slots, section capacity cap, enlistment switch and unit ceiling, soft-constraint weights, engine budgets)
- **Survey invitation + survey response** (ISO 25010 evaluation data, FR-EVAL)
- **Feedback report + feedback screenshot** (bug reports, suggestions and other feedback, with status, reply, internal note and optional screenshot, FR-FDBK)

---

## 6. Explicit Exclusions (Out of Scope)

1. **Tuition payment / financial functions** — down payments, fee computation, official receipts, all financial transaction management (handled by existing cashiering under separate accounting controls; no financial data stored in SEN-GEN).
2. **Multi-campus network integration** and cross-institutional enrollment.
3. **External government portal integration** (e.g., TESDA Registry System).
4. **Direct integration with apply.sti.edu** (SEN-GEN is a purpose-built alternative, not a patch).
5. **Machine learning / predictive AI** — the CSP engine is deterministic, rule-based AI requiring no training data (deliberate design decision; a stable foundation for possible future predictive features).
6. Evaluation generalization beyond STI Alaminos.

---

## 7. System Architecture & Technology Stack

Three-tier web application:

| Layer | Technology | Responsibility |
|-------|-----------|----------------|
| **Client (Front-End)** | React JS (Vite), React Router, FullCalendar | Role-differentiated interfaces; REST over HTTPS plus a SignalR subscription for live report refresh |
| **Application (Back-End)** | ASP.NET Core Minimal APIs + EF Core, SignalR, ClosedXML (.xlsx) and PDF rendering, hosted on IIS | Business logic, CSP scheduling engine, RBAC validation, ETL pipeline, email dispatch, authentication and two-factor middleware, reporting and exports; OpenAPI/Swagger with JWT auth in development |
| **Data** | Microsoft SQL Server | All persistent data: users, documents, SIS records, sections, rooms, schedules, slot transactions, notification logs, audit trail |

### 7.1 Vertical Slice Architecture mapping

Each FDD feature is implemented as a self-contained vertical slice (request → validation → handler → persistence → response), organized under `Features/` on the server and `src/features/` on the client:

```
SENGENSystem.Server/
  Common/            // cross-cutting: persistence (DbContext + migrations), auth (JWT,
                     //   claims elevation, one-time tokens, student provisioning),
                     //   auditing, notifications (email + in-app), validation
  Domain/            // entities and enums shared across slices
  Features/
    Auth/            // Register, Login, TwoFactor, Me, ForgotPassword   (FR-AUTH)
    Profile/         // UpdateProfile, ChangePassword, ChangeEmail, 2FA  (FR-AUTH)
    UserManagement/  // admin account management                        (FR-AUTH-07)
    Documents/       // requirements catalog + checklist + reminders     (FR-DOC)
    Registration/    // digital SIS, term activation, student number     (FR-SIS)
    PreEnrollment/   // ETL .xlsx import + pre-authorization             (FR-PRE)
    AcademicSetup/   // school years, semesters, buildings, rooms, class sections
    Curriculum/      // curricula + subjects                            (FR-SCHED-04)
    FacultyLoad/     // load allocation + time preferences               (FR-FAC)
    Scheduling/      // CSP engine, board overrides, finalize, my schedule
    Enlistment/      // slot selection + approval                        (FR-ENL)
    EnrollmentCycle/ // term stage control                               (FR-CYC)
    Publishing/      // schedule publish/distribute                      (FR-PUB)
    Dashboard/       // semester-aware metrics + transparency            (FR-DASH)
    Analytics/       // room utilization deep-dive                       (FR-DASH)
    Reports/         // reports, faculty loading, room grid, exports, live hub (FR-RPT)
    SystemParameters/// institutional parameters                         (FR-PARAM)
    Notifications/   // in-app notification feed                         (FR-NOTIF)
    Navigation/      // role-scoped nav badges                           (FR-NOTIF-04)
    Audit/           // accountability log read                          (FR-AUD)
    Survey/          // ISO 25010 rating survey                          (FR-EVAL)
    Feedback/        // bug reports and feedback, triage, notices        (FR-FDBK)

sengensystem.client/src/
  features/
    auth/ profile/ users/ documents/ registration/ pre-enrollment/
    academic/ curriculum/ faculty/ scheduling/ enlistment/ enrollment-stage/
    publishing/ dashboard/ analytics/ reports/ parameters/ notifications/
    audit/ survey/ feedback/ settings/ help/
    shell/           // app layout, role-filtered nav, table controls, nav badges
```

### 7.2 FDD build order (Plan by Feature — dependency-aware)

1. ✅ **Foundation**: user authentication, RBAC, SQL Server schema (Register/Login/Me, Profile, JWT + role authorization, app shell with role-filtered navigation, EF Core migrations).
2. ✅ **Core CSP scheduling engine** — engine + generate/get-schedule API and the Academic-Head generate/review UI; supporting setup (Academic Setup, Curriculum & Subjects incl. weekly hours, Faculty Load allocation); manual overrides via the drag-and-drop Schedule Board (FR-FAC-02); faculty My-schedule view (FR-FAC-05); **faculty time-slot preferences (FR-SCHED-03) and curriculum prerequisite/co-requisite awareness (FR-SCHED-04)**.
3. ✅ **Student-facing enlistment interface** (FR-DOC, FR-SIS, FR-PRE, FR-ENL, FR-PUB) — digital SIS registration, document checklist board + reminders, term activation, schedule publishing, identity link + pre-authorization, **subject enlistment with Registrar slot approvals**, and the pre-enrollment .xlsx ETL import.
4. ✅ **Administrative dashboard and notification modules** — audit trail (FR-AUD) covering every listed category; user management (FR-AUTH-07); the full email/notification subsystem (FR-NOTIF); **live semester-scoped dashboard metrics (FR-DASH) and exportable reports (FR-RPT)**.
5. ✅ **Institutional hardening and evaluation** — enrollment-cycle stage control (FR-CYC); configurable admission-requirement catalog (FR-DOC-06/07); School-Admin system parameters incl. engine tuning (FR-PARAM, FR-SCHED-12); room-kind and lecture–laboratory scheduling (FR-SCHED-09/10) and draft finalization (FR-SCHED-11); account-lifecycle self-service — password reset, email change, opt-in 2FA, SIS-provisioned student logins (FR-AUTH-10…13); in-app notifications and nav badges (FR-NOTIF-03/04); the institution's own reporting instruments and bulk exports (FR-RPT-03/04) with live SignalR refresh (FR-RPT-05); and the built-in ISO 25010 rating survey (FR-EVAL).
6. ✅ **User feedback loop**: in-app bug reports and feedback with screenshot, admin triage, and thank-you and resolution notices by bell and email (FR-FDBK).

---

## 8. Acceptance & Evaluation Criteria

- Each feature is documented with acceptance criteria derived from stakeholder interviews and ISO 25010 dimensions, and is validated/accepted by stakeholders (FDD Phase 5).
- Unit tests are written for all scheduling engine functions and API endpoints prior to integration.
- Post-deployment: ISO 25010 questionnaire (content-validated by a panel of 3 IT experts) administered to the 45 respondents; scores computed by average weighted mean and interpreted: 4.50–5.00 Excellent, 3.50–4.49 Very Good, 2.50–3.49 Good, 1.50–2.49 Fair, 1.00–1.49 Poor.
- Primary success benchmark: **overall weighted mean ≥ 4.00**.
