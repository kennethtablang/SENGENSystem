# Chapter 4 — Features of the Proposed SEN-GEN System

**SEN-GEN: Student Enrollment and Constraint Satisfaction Problem-Based Generative Class Scheduling Engine for STI Alaminos**

| | |
|---|---|
| **Purpose** | Ordered list of system features for **Objective 2** of the study: *"To describe the features of the proposed Student Enrollment with Generative Scheduling System for STI Alaminos."* |
| **Basis** | `SEN-GEN_Revised_Enrollment_v22.docx` (Chapter I Scope and Limitation, Conceptual Framework outputs, Chapter III System Architecture), checked against the features actually built in the repository (`SENGENSystem.Server/Features`, `sengensystem.client/src/features`). |
| **Order** | Follows how a user meets the system: secure login and account security first, then the enrollment pipeline (document submission → registration → pre-authorization), academic setup, generative scheduling, subject enlistment, and finally administration, reporting, bug reports and feedback, and the ISO 25010 evaluation survey. |
| **Screenshots** | Each feature has a plate. Screenshot files are named to match the plate (for example `fig4-01-secure-login.png` is Plate 4.1) and are kept in `assets/chapter4-screenshots/`. They were recaptured for v35 from the development build in a 980 px wide window at 2x, with the large text size and the collapsed sidebar, so the text prints at about 7 to 8 pt. Only sample accounts and sample student data are shown (no real names, emails or birth dates). All 49 plates are inserted in `SEN-GEN_Revised_Enrollment_v36.docx`. Since v36 the file names no longer match every plate number: the SIS privacy notice was added as Plate 4.8 (`fig4-07b-sis-privacy-notice.png`), so a file named `fig4-n` (n of 8 or more) is Plate 4.(n+1). The survey results panel of Plate 4.49 shows the page before any responses were collected; recapture it after the survey is run. |

---

## Summary list of features

| No. | Feature | Primary users | Screen |
|---|---|---|---|
| **A. Access and account security** ||||
| 1 | Secure Login with Two-Factor Authentication | All users | `/login` |
| 2 | Role-Based Access Control (RBAC) and Role-Differentiated Interface | All users | Sidebar, every page |
| 3 | Forgot Password and Secure Password Reset | All users | `/forgot-password`, `/reset-password` |
| 4 | Forced First-Login Password Change and Session Revocation | Students, all users | Automatic |
| 5 | User Profile and Account Security Settings | All users | `/profile` |
| **B. Student enrollment management** ||||
| 6 | Student Landing Page | Public / prospective students | `/` (signed out) |
| 7 | Digital Student Information Sheet (SIS) Registration | New students, transferees | `/register-sis` |
| 8 | Automatic Student Account Provisioning | System | Automatic |
| 9 | Returning Student Term Activation | Returning students | `/term-activation` |
| 10 | Term Activation Validation and Control | Admission Officer, Registrar | `/term-activations`, `/term-activation-control` |
| 11 | Registration (SIS) Management and Confirmation | Registrar | `/registrations` |
| 12 | My SIS and Student Account Linking | Students | `/my-registration` |
| 13 | Configurable Admission Requirements Catalog | Admission Officer | `/documents` (Requirements) |
| 14 | Document Requirements Checklist, Import/Export and Reminders | Admission Officer, Students | `/documents` |
| 15 | Official Student Number Assignment | Admission Officer | `/assign-student-number` |
| 16 | Transferee Credit Evaluation | Registrar, Admission Officer, Academic Head | `/evaluate-transferee` |
| 17 | Academic Records (Subject History) | Registrar, Academic Head | `/academic-records` |
| 18 | ETL-Based Pre-Enrollment Import (.xlsx) | Registrar | `/pre-enrollment` |
| 19 | Student Pre-Authorization (Single and Bulk) | Admission Officer, Registrar | `/pre-authorization` |
| 20 | Enrollment Stage Control | Academic Head, School Admin | Top-bar stage ticker |
| **C. Academic setup** ||||
| 21 | School Year and Semester Management | School Admin | `/school-years`, `/semesters` |
| 22 | Building and Room Management (Room Kinds) | School Admin | `/buildings` |
| 23 | Subject and Curriculum Management | Academic Head | `/subjects` |
| 24 | Class Section Management | Academic Head | `/class-sections` |
| 25 | Curriculum Prospectus Generation | Registrar, Academic Head, Admission Officer | `/prospectus` |
| **D. Generative class scheduling and faculty load** ||||
| 26 | Faculty Load Management and Time Preferences | Academic Head | `/faculty-load` |
| 27 | CSP-Based Generative Scheduling Engine | Academic Head | `/scheduling/generate` |
| 28 | Schedule Review and Finalization | Academic Head | `/scheduling/review` |
| 29 | Schedule Board (Manual Scheduling Override) with Conflict Detection | Academic Head | `/scheduling/board` |
| 30 | Schedule Amendments and Re-Notification | Academic Head (system notifies) | `/scheduling/board` |
| 31 | Schedule Publishing and Distribution (By Class, Week, Day) | Registrar | `/publishing` |
| **E. Student subject enlistment** ||||
| 32 | Student Subject Enlistment with Real-Time Slot Availability | Students | `/enlistment` |
| 33 | Enlistment Approval Workflow and Capacity Control | Registrar | `/approvals` |
| 34 | My Subjects and Certificate of Registration (COR) | Students | `/my-subjects` |
| 35 | My Schedule (Student and Faculty Timetable) | Students, Faculty | `/schedule` |
| **F. Administration, reports and analytics** ||||
| 36 | Semester-Aware Administrative Dashboard | All staff (role-specific) | `/` |
| 37 | Scheduling Transparency Panel | Academic Head, Registrar, School Admin | `/` (dashboard) |
| 38 | Reports and Analytics with Excel Export and Live Refresh | Registrar, Academic Head, School Admin | `/reports` |
| 39 | Room Utilization Analysis | Registrar, Academic Head, School Admin | `/analytics/room-utilization` |
| 40 | Faculty Academic Load Reports (Confirmation of Faculty Loading) | Registrar, Academic Head | `/reports/faculty-load` |
| 41 | Automated Email and In-App Notifications | All users | Bell icon, `/notifications` |
| 42 | Email Outbox Monitoring | School Admin | `/outbox` |
| 43 | User Management | Super Admin | `/users` |
| 44 | System Parameters Configuration | Super Admin | `/parameters` |
| 45 | Audit Trail | School Admin | `/audit` |
| 46 | Personal Settings and Help & About | All users | `/settings`, `/help` |
| 47 | Bug Report and Feedback with Resolution Notices | All users; School Admin and Super Admin (triage) | `/feedback`, `/feedback-admin` |
| 48 | ISO/IEC 25010 Evaluation Survey Module | Super Admin, respondents | `/survey-recipients`, `/survey-admin`, `/survey` |

---

## A. Access and Account Security

### 1. Secure Login with Two-Factor Authentication

**Users:** All six roles (School Admin, Academic Head, Registrar, Admission Officer, Faculty Member, Student) · **Screen:** `/login`

The Secure Login is the entry point of SEN-GEN. Users sign in with their registered email address and password. Passwords are never stored in readable form; only salted hashes are kept in the SQL Server database. Repeated failed attempts are throttled to resist password-guessing attacks. When a user turns on two-factor authentication (2FA), a 6-digit code is emailed after the password step, and access is granted only after the code is entered; the code can be resent. Every successful and failed login is recorded in the audit trail. After signing in, the user lands on a dashboard built for their role.

- Email and password authentication with token-based (JWT) sessions
- Login throttling after repeated failed attempts
- Optional emailed 6-digit 2FA code, with resend
- Successful and failed logins written to the audit trail

> **Plate 4.1.** Secure Login page — `chapter4-screenshots/fig4-01-secure-login.png`
>
> ![Plate 4.1 Secure Login](chapter4-screenshots/fig4-01-secure-login.png)

### 2. Role-Based Access Control (RBAC) and Role-Differentiated Interface

**Users:** All users · **Screen:** Sidebar and every page

SEN-GEN enforces role-based access control on every screen and every API endpoint, as described in the System Architecture (Chapter III). Each role sees only the menu items and data that match its institutional responsibility, and any attempt to reach another role's function is refused by the server. The School Admin automatically inherits the permissions of every institutional role, while the Super Admin additionally controls user accounts, system parameters and the research survey. The top bar shows the active term and its current enrollment stage to everyone, and a quick search finds any screen the user is allowed to open. Sidebar badges show live counts of outstanding work, such as pending approvals or registrations awaiting confirmation.

| Role | Main functions |
|---|---|
| Student | Document checklist, SIS, subject enlistment, schedule, prospectus and COR |
| Faculty Member | Teaching schedule with section seat counts, notifications |
| Admission Officer | Requirements catalog, checklists, term activations, student numbers, pre-authorization, transferee evaluation |
| Registrar | SIS confirmation, pre-enrollment import, enlistment approvals, academic records, publishing, reports |
| Academic Head | Faculty load, schedule generation and adjustment, subjects, curricula, sections, enrollment stage |
| School Admin | All of the above plus school years, semesters, buildings, rooms, email outbox and audit trail |
| Super Admin | All of the above plus user management, system parameters and the ISO 25010 survey |

> **Plate 4.2.** Role-differentiated sidebar and dashboard (Registrar vs. Student view) — `chapter4-screenshots/fig4-02-rbac-navigation.png`
>
> ![Plate 4.2 RBAC navigation](chapter4-screenshots/fig4-02-rbac-navigation.png)
>
> *Faculty Member view, for comparison with the Registrar view above* — `chapter4-screenshots/fig4-02b-faculty-dashboard.png`
>
> ![Faculty Member view, for comparison with the Registrar view above](chapter4-screenshots/fig4-02b-faculty-dashboard.png)

### 3. Forgot Password and Secure Password Reset

**Users:** All users · **Screens:** `/forgot-password`, `/reset-password`

A user who forgets their password requests a reset link by email. The link is single-use and expires after 60 minutes. The system gives the same reply whether or not the email address exists, so the feature cannot be used to discover which accounts are registered, in line with the Data Privacy Act of 2012 (RA 10173). The new password must meet the password policy (at least 8 characters with letters and digits).

> **Plate 4.3.** Forgot Password and Reset Password pages — `chapter4-screenshots/fig4-03-forgot-password.png`
>
> ![Plate 4.3 Forgot password](chapter4-screenshots/fig4-03-forgot-password.png)

### 4. Forced First-Login Password Change and Session Revocation

**Users:** Students (first login), all users · **Where:** Automatic

A student whose account was created automatically from the SIS receives a temporary password and must replace it before any other screen opens. Whenever a password is changed or reset, or an account is deactivated, SEN-GEN signs out every other open session of that account, so a stolen or forgotten session cannot continue to be used.

> **Plate 4.4.** Forced password change on first login — `chapter4-screenshots/fig4-04-forced-password-change.png`
>
> ![Plate 4.4 Forced password change](chapter4-screenshots/fig4-04-forced-password-change.png)

### 5. User Profile and Account Security Settings

**Users:** All users · **Screen:** `/profile`

The Profile page lets every user manage their own account: edit their name and avatar, change their password, change their email address (confirmed through a link sent to the new address, so the change cannot bypass verification), and turn two-factor authentication on or off. Students also see their student record card showing the official student number (or *Not yet assigned*), registration number, program and year level.

> **Plate 4.5.** User Profile page — `chapter4-screenshots/fig4-05-profile.png`
>
> ![Plate 4.5 Profile](chapter4-screenshots/fig4-05-profile.png)

---

## B. Student Enrollment Management

This group digitizes the first two stages of enrollment at STI Alaminos, **document submission** and **registration**, and prepares students for the third stage, **subject enlistment**. Tuition payment (the fourth stage) remains with the cashier, as stated in the Scope and Limitation.

### 6. Student Landing Page

**Users:** Public, prospective and returning students · **Screen:** `/` (signed out)

The landing page is the first page a visitor sees before signing in. It explains the enrollment process at STI Alaminos and directs each kind of student to the right path: new students and transferees to the digital SIS, returning students to term activation, and existing users to sign in. Staff sign in through the separate `/login` page.

> **Plate 4.6.** Student Landing Page — `chapter4-screenshots/fig4-06-landing-page.png`
>
> ![Plate 4.6 Landing page](chapter4-screenshots/fig4-06-landing-page.png)

### 7. Digital Student Information Sheet (SIS) Registration

**Users:** New students and transferees · **Screen:** `/register-sis`

The digital SIS replaces the paper Student Information Sheet and directly answers the documented gaps of the apply.sti.edu portal (Chapter I). The form follows the layout of the official paper SIS and captures personal details, a structured Philippine address (region → province → city/municipality → barangay, from a bundled PSGC dataset that works even offline), guardian information, program and student type. All text is stored in ALL CAPS to match the paper SIS and the school's records system, which enforces consistent name capitalization. Every required field is validated, and submission is refused until the student accepts the terms and conditions and the privacy notice; the acceptance time is recorded. The SIS accepts submissions only during the enrollment stages that allow registration.

- Official-form layout matching the paper SIS
- PSGC cascading address picker
- ALL-CAPS enforcement and field-by-field validation
- Mandatory terms-and-conditions and privacy consent with timestamp
- Registration number issued on submit, with a confirmation email
- Privacy and security notice shown each time the form is opened (added in v36)

> **Plate 4.7.** Digital Student Information Sheet — `chapter4-screenshots/fig4-07-sis-registration.png`
>
> ![Plate 4.7 Digital SIS](chapter4-screenshots/fig4-07-sis-registration.png)

Before any personal data can be entered, the form shows a privacy and security notice every time it is opened. Because the SIS needs no account and can be filled out on any device, it reminds the student to enter only their own information, use a trusted device (and close the browser on a shared or public computer), check the site address (the school never asks for this information through social media, chat or text), use an email address only they can open (the temporary password is sent there), and keep their password and registration number private. It also states that the data are encrypted in transit, seen only by the offices that need them, and used only for enrollment under RA 10173. The student can only continue or go back; Esc and clicking outside do nothing. On a first visit it waits until the site-wide terms and privacy pop-up is accepted. (FR-SIS-15)

> **Plate 4.8.** Privacy and security notice of the digital SIS. `chapter4-screenshots/fig4-07b-sis-privacy-notice.png`
>
> ![Plate 4.8 SIS privacy and security notice](chapter4-screenshots/fig4-07b-sis-privacy-notice.png)

### 8. Automatic Student Account Provisioning

**Users:** System (for new, transferee and returning students) · **Where:** Automatic

When a SIS is submitted or a term activation is validated, SEN-GEN automatically creates the student's login account, emails a temporary password to the address given on the SIS, and builds the student's document checklist from the requirements catalog. Students therefore never need to be encoded manually by staff.

> **Plate 4.9.** Account provisioning email with temporary password — `chapter4-screenshots/fig4-08-provisioning-email.png`
>
> ![Plate 4.9 Account provisioning email](chapter4-screenshots/fig4-08-provisioning-email.png)

### 9. Returning Student Term Activation

**Users:** Returning students · **Screen:** `/term-activation`

Returning students do not fill in a new SIS. Instead, they identify themselves with their official student number and last name. The system shows the year level and term they are activating into, and the student confirms both before the request is filed for the Admission Officer. The form is available only while term activation is open.

> **Plate 4.10.** Term Activation page — `chapter4-screenshots/fig4-09-term-activation.png`
>
> ![Plate 4.10 Term activation](chapter4-screenshots/fig4-09-term-activation.png)

### 10. Term Activation Validation and Control

**Users:** Admission Officer (validation); Registrar and Academic Head (control) · **Screens:** `/term-activations`, `/term-activation-control`

The Admission Officer reviews each returning student's activation request and validates it, accepting the system-derived year level or overriding it for a repeating student or one returning from leave. Requests where the confirmed year level disagrees with the record are flagged. A separate control page lets the Registrar or Academic Head open or close the public term-activation form for the whole institution and shows how many requests are pending.

> **Plate 4.11.** Term Activation validation queue — `chapter4-screenshots/fig4-10-term-activation-validation.png`
>
> ![Plate 4.11 Term activation validation](chapter4-screenshots/fig4-10-term-activation-validation.png)
>
> *Term Activation Control* — `chapter4-screenshots/fig4-10b-term-activation-control.png`
>
> ![Term Activation Control](chapter4-screenshots/fig4-10b-term-activation-control.png)

### 11. Registration (SIS) Management and Confirmation

**Users:** Registrar, Admission Officer · **Screen:** `/registrations`

The Registrar and the Admission Officer work through the queue of submitted SIS records for the active term. Each record opens in a drawer that shows the student's details and document checklist; **Edit details** lets either office correct the personal information, address, last school attended, and parents and guardian. The student is notified of the fields changed, and each old and new value is kept in the audit trail. Only the Registrar can change the email (announced to both offices and the Super Admin) and **confirm** a registration, which emails the student, or reject it. A rejected registration leaves the queue; a View rejected button lists the rejected registrations, and the Registrar can restore one to the queue if it was rejected by mistake. The Registrar can see and, with an audit record, override the student's year level, and can download a confirmed student's Certificate of Registration (COR) as a PDF.

> **Plate 4.12.** Registration (SIS) management queue and record drawer (in edit mode) — `chapter4-screenshots/fig4-11-registrations.png`
>
> ![Plate 4.12 Registration management](chapter4-screenshots/fig4-11-registrations.png)

### 12. My SIS and Student Account Linking

**Users:** Students · **Screen:** `/my-registration`

Students can view their own SIS and update their personal information, address, last school attended, and parents and guardian at any time, before or after the Registrar confirms it; a confirmed registration stays confirmed, and only a rejected one is locked. Program, student type and email are changed only through the Registrar's office. Every update notifies the Admission Officer, the Registrar and the Super Admin, naming the fields changed and linking to the record, and is kept in the audit trail with the old and new values. A student who created an account separately can link it to their SIS record by giving three matching facts (student number, SIS email and date of birth), which prevents anyone from claiming another student's record.

> **Plate 4.13.** My SIS page — `chapter4-screenshots/fig4-12-my-sis.png`
>
> ![Plate 4.13 My SIS](chapter4-screenshots/fig4-12-my-sis.png)

### 13. Configurable Admission Requirements Catalog

**Users:** Admission Officer, Registrar, School Admin · **Screen:** *Manage requirements* on `/documents`

Instead of a fixed list, admission requirements (such as Form 138/137, PSA birth certificate, good moral certificate, transcript of records and health papers) are kept in a catalog that the Admission Officer maintains without any code change. Each requirement can be limited to specific programs (for example, health papers only for hospitality programs) and to specific student types (new students, transferees or both). Requirements can be flagged as *required for pre-authorization*; the rest are still tracked but do not block enlistment. Archiving a requirement keeps old checklists intact.

> **Plate 4.14.** Requirements catalog — `chapter4-screenshots/fig4-13-requirements-catalog.png`
>
> ![Plate 4.14 Requirements catalog](chapter4-screenshots/fig4-13-requirements-catalog.png)

### 14. Document Requirements Checklist, Import/Export and Reminders

**Users:** Admission Officer (manage); Students (view own) · **Screen:** `/documents`

This feature replaces the Admission Officer's spreadsheet checklist with a structured, auditable digital checklist. Every enrollee of the active term is listed with their submitted and missing papers. Students hand in their papers in person, and the Admission Officer records each paper's status (for example *not submitted*, *original*, *photocopy*, *certificate of grades*); the system records who verified it and when. The checklist can be exported to and imported from the office's existing .xlsx/.csv workbook layouts, matching students by Student ID first, then by name. The Admission Officer can email every incomplete enrollee, or one named student, the exact list of papers they still owe. Students see their own checklist (read-only) to track what the office has received.

> **Plate 4.15.** Document Requirements Checklist — `chapter4-screenshots/fig4-14-document-checklist.png`
>
> ![Plate 4.15 Document checklist](chapter4-screenshots/fig4-14-document-checklist.png)

### 15. Official Student Number Assignment

**Users:** Admission Officer · **Screen:** `/assign-student-number`

The official student number is issued by the school's separate student-records system. SEN-GEN lets the Admission Officer record that number against each registration. Numbers must be unique, every assignment is audited, and the page shows *still to number*, *already numbered* and *all* views with running totals.

> **Plate 4.16.** Assign Student Number page — `chapter4-screenshots/fig4-15-assign-student-number.png`
>
> ![Plate 4.16 Assign student number](chapter4-screenshots/fig4-15-assign-student-number.png)

### 16. Transferee Credit Evaluation

**Users:** Registrar, Admission Officer, Academic Head, School Admin · **Screen:** `/evaluate-transferee`

Transferees must have their previous subjects evaluated before they can enlist. The evaluation sheet lists the student's whole curriculum in order; each subject is marked **Credited** (recording the previous school's subject and grade) or **To take**. Running totals of credited units and the derived year level update live. The evaluation can be saved over several sittings and is completed only when every subject has a verdict; completing it sets the year level and opens the student's enlistment. It can be reopened for corrections and printed as a signable PDF.

> **Plate 4.17.** Transferee Credit Evaluation sheet — `chapter4-screenshots/fig4-16-transferee-evaluation.png`
>
> ![Plate 4.17 Transferee evaluation](chapter4-screenshots/fig4-16-transferee-evaluation.png)

### 17. Academic Records (Subject History)

**Users:** Registrar, Academic Head · **Screen:** `/academic-records`

Academic Records hold each student's result per subject and term, recorded as **passed**, **failed** or **dropped** (grades themselves stay in the student-records system). History can be entered term by term or imported in bulk from an .xlsx template. This record drives prerequisite checks, retakes of failed subjects, skipping of already-passed subjects, and year-level advancement.

> **Plate 4.18.** Academic Records page — `chapter4-screenshots/fig4-17-academic-records.png`
>
> ![Plate 4.18 Academic records](chapter4-screenshots/fig4-17-academic-records.png)

### 18. ETL-Based Pre-Enrollment Import (.xlsx)

**Users:** Registrar · **Screen:** `/pre-enrollment`

The pre-enrollment import implements the Extract, Transform, Load (ETL) process described in Chapters I and II. The Registrar downloads an .xlsx template, fills it with the list of prospective students, and uploads it. The system **extracts** each row, **validates** required fields and email/date formats, **transforms** the data into the target records (names, student numbers and checklists), and **loads** it into the database. Duplicates are detected by email and by name plus birth date, both inside the file and against existing records. A row-by-row report shows which rows loaded and why any row failed; valid rows load even when others fail, and re-importing the same file is safe.

> **Plate 4.19.** Pre-Enrollment Import with row-by-row report — `chapter4-screenshots/fig4-18-pre-enrollment-import.png`
>
> ![Plate 4.19 Pre-enrollment import](chapter4-screenshots/fig4-18-pre-enrollment-import.png)

### 19. Student Pre-Authorization (Single and Bulk)

**Users:** Admission Officer, Registrar, School Admin · **Screen:** `/pre-authorization`

Pre-authorization clears a student for online subject slot selection. Each student of the active term is shown as **Ready**, **Blocked** or **Cleared**, with the count of submitted papers. A student can be authorized only after their SIS is confirmed by the Registrar and the papers flagged *required for pre-authorization* are recorded; when a student is blocked, the reason is named. A bulk mode clears many students at once, skipping and listing any blocked students with their reasons. A clearance can be revoked.

> **Plate 4.20.** Pre-Authorization queue — `chapter4-screenshots/fig4-19-pre-authorization.png`
>
> ![Plate 4.20 Pre-authorization](chapter4-screenshots/fig4-19-pre-authorization.png)

### 20. Enrollment Stage Control

**Users:** Academic Head, School Admin · **Where:** Stage panel from the top-bar ticker

Each term moves through five stages: **Preparation → Registration → Document submission → Subject enlistment → Enrollment closed**. The Academic Head or School Admin advances the term one stage at a time or sets a stage to correct a mistake. The stage is enforced across the system: the SIS accepts submissions only in the right stages, and seat requests are accepted only during *Subject enlistment* while enlistment is open.

> **Plate 4.21.** Enrollment stage ticker and stage control — `chapter4-screenshots/fig4-20-enrollment-stage.png`
>
> ![Plate 4.21 Enrollment stage control](chapter4-screenshots/fig4-20-enrollment-stage.png)

---

## C. Academic Setup

These features hold the institutional data that the scheduling engine needs as input: the academic calendar, rooms, subjects, curricula and class sections (Conceptual Framework, Input phase).

### 21. School Year and Semester Management

**Users:** School Admin · **Screens:** `/school-years`, `/semesters`

The School Admin creates school years and their First and Second Semesters, and sets which one is **active**. Exactly one semester is active at a time, and every queue, dashboard and report follows it, which makes SEN-GEN semester-aware. A finished term can be **archived**, freezing its schedule while keeping its data for reports. Activating a new semester clears last term's work from every queue while keeping institutional settings.

> **Plate 4.22.** School Years and Semesters pages — `chapter4-screenshots/fig4-21-school-years-semesters.png`
>
> ![Plate 4.22 School years and semesters](chapter4-screenshots/fig4-21-school-years-semesters.png)
>
> *School Years page* — `chapter4-screenshots/fig4-21a-school-years.png`
>
> ![School Years page](chapter4-screenshots/fig4-21a-school-years.png)

### 22. Building and Room Management (Room Kinds)

**Users:** School Admin · **Screen:** `/buildings` (Buildings & rooms)

Buildings and rooms are managed on one page: each campus building is shown as a card that lists the rooms inside it, with their seating capacity and **room kind**: lecture room, computer laboratory or kitchen laboratory. Each card has its own Add room button, so a room is created in the building it belongs to. The scheduling engine uses the room kind as a hard constraint, so a laboratory class is never placed in an ordinary lecture room.

> **Plate 4.23.** Rooms page — `chapter4-screenshots/fig4-22-rooms.png`
>
> ![Plate 4.23 Rooms](chapter4-screenshots/fig4-22-rooms.png)
>
> *Buildings page* — `chapter4-screenshots/fig4-22a-buildings.png`
>
> ![Buildings page](chapter4-screenshots/fig4-22a-buildings.png)

### 23. Subject and Curriculum Management

**Users:** Academic Head, School Admin · **Screen:** `/subjects`

The Academic Head maintains each program's curriculum and its subjects. A subject has a code, title, units, weekly contact hours, delivery mode (lecture only, laboratory only, or lecture–laboratory), the required laboratory kind, and its prerequisites. Subjects are placed by year level and term. Curricula are versioned by the school years they apply to, one curriculum is active per program, and continuing students stay on the curriculum of the year they entered. This curriculum structure lets the engine and the enlistment module respect prerequisite and co-requisite rules (Veenstra & Vis, 2023).

> **Plate 4.24.** Subjects and Curriculum page — `chapter4-screenshots/fig4-23-subjects-curriculum.png`
>
> ![Plate 4.24 Subjects and curriculum](chapter4-screenshots/fig4-23-subjects-curriculum.png)

### 24. Class Section Management

**Users:** Academic Head, School Admin · **Screen:** `/class-sections`

Class sections are the student blocks (program · year level · section, for example BSIT 1-A) for a semester, each linked to the curriculum it follows. The scheduling engine can also create the sections it needs automatically from the faculty load when a new term starts.

> **Plate 4.25.** Class Sections page — `chapter4-screenshots/fig4-24-class-sections.png`
>
> ![Plate 4.25 Class sections](chapter4-screenshots/fig4-24-class-sections.png)

### 25. Curriculum Prospectus Generation

**Users:** Registrar, Academic Head, Admission Officer · **Screen:** `/prospectus`

Staff choose a program curriculum and a year level (or the whole program) and download a printable PDF prospectus showing subjects term by term with units, the lecture/laboratory split, prerequisites and running totals.

> **Plate 4.26.** Curriculum Prospectus PDF — `chapter4-screenshots/fig4-25-prospectus.png`
>
> ![Plate 4.26 Prospectus](chapter4-screenshots/fig4-25-prospectus.png)

---

## D. Generative Class Scheduling and Faculty Load

This group is the core of SEN-GEN: the **CSP-Based Generative Scheduling Engine**, the deterministic, rule-based artificial intelligence component described in Chapters I to III.

### 26. Faculty Load Management and Time Preferences

**Users:** Academic Head, School Admin · **Screen:** `/faculty-load`

Following STI's loading guidelines, the Academic Head assigns subjects to faculty members per class section for each semester (for example, CS301 → BSCS 3-A). A subject-and-section pair belongs to only one faculty member. Each member's running units are shown against their **maximum load** with a load bar, and any assignment that would exceed the ceiling is refused. The Academic Head also records each member's **preferred teaching windows**, which the engine tries to honor. This feature closes the monitoring gap identified in Chapter I, since load balance can now be seen at a glance instead of through manual cross-referencing.

> **Plate 4.27.** Faculty Load Management with load bars — `chapter4-screenshots/fig4-26-faculty-load.png`
>
> ![Plate 4.27 Faculty load](chapter4-screenshots/fig4-26-faculty-load.png)

### 27. CSP-Based Generative Scheduling Engine

**Users:** Academic Head, School Admin · **Screen:** `/scheduling/generate`

The engine models scheduling as a Constraint Satisfaction Problem in which class meetings are the variables and room, day and time slot are the values (Russell & Norvig, 2021). With one action, it places every allocated class of the semester into a room and time slot. Lecture–laboratory subjects are scheduled as two separate meetings, each in the correct kind of room. The engine checks prerequisite ordering before solving and keeps co-requisites offered together. Typical runs finish well under 30 seconds, and the same arrangement can be reproduced from unchanged inputs by entering its arrangement number.

| Hard constraints (never violated) | Soft constraints (optimized) |
|---|---|
| No room double-booking | Faculty preferred time windows |
| No faculty double-booking | Fewer idle gaps for students and faculty |
| No overlapping classes for the same section | Right-sized rooms |
| Room capacity respected | |
| Faculty load ceilings respected | |
| Correct room kind (lecture, computer lab, kitchen lab) | |

- Generation settings: teaching-day start time, soft-constraint weights, time and step budgets
- Progress display, placement summary and optimization report after each run
- Double confirmation, with the number of affected classes and students, before replacing a published schedule

> **Plate 4.28.** Generate Schedule page with optimization report — `chapter4-screenshots/fig4-27-generate-schedule.png`
>
> ![Plate 4.28 Generate schedule](chapter4-screenshots/fig4-27-generate-schedule.png)

### 28. Schedule Review and Finalization

**Users:** Academic Head · **Screens:** `/scheduling/review`, `/scheduling/generate`

The generated schedule is reviewed grouped by cohort, with its status shown as **Draft**, **Finalized** (ready to publish) or **Published**. When satisfied, the Academic Head **finalizes** the draft, which locks it against regeneration and manual edits so the Registrar can publish it. A finalized schedule can be reopened for further changes.

> **Plate 4.29.** Schedule Review page — `chapter4-screenshots/fig4-28-schedule-review.png`
>
> ![Plate 4.29 Schedule review](chapter4-screenshots/fig4-28-schedule-review.png)

### 29. Schedule Board (Manual Scheduling Override) with Conflict Detection

**Users:** Academic Head, School Admin · **Screen:** `/scheduling/board`

The Schedule Board is a calendar-style, drag-and-drop weekly timetable for adjusting the generated schedule, answering the documented need for manual overrides in about 12% of generated assignments (Zhou, 2025). Assigned subjects are dragged from a pool onto the grid, and placed blocks can be moved, resized or removed. Every change is checked live for room, faculty and section clashes and for the correct room kind, and a refused change states the reason. In the *all rooms* view, dropping a subject opens a room picker that greys out unavailable rooms (with the reason) and lists the best-fitting room first. A Weekly Hours Tracker shows plotted versus required hours per subject, faculty member and section, and each subject keeps one color across the system.

> **Plate 4.30.** Schedule Board with Weekly Hours Tracker — `chapter4-screenshots/fig4-29-schedule-board.png`
>
> ![Plate 4.30 Schedule board](chapter4-screenshots/fig4-29-schedule-board.png)

### 30. Schedule Amendments and Re-Notification

**Users:** Academic Head (system notifies faculty and students) · **Screen:** `/scheduling/board`

Changing a class that has already been published asks for confirmation, flags the class as **amended** (shown with a dashed outline), and automatically notifies the faculty member and every student holding a seat in that class by in-app notice and email, describing the change in plain words. Amended classes are also flagged on the student's schedule and Certificate of Registration.

> **Plate 4.31.** Amended class on the Schedule Board and amendment notice — `chapter4-screenshots/fig4-30-schedule-amendment.png`
>
> ![Plate 4.31 Schedule amendment](chapter4-screenshots/fig4-30-schedule-amendment.png)

### 31. Schedule Publishing and Distribution (By Class, Week, Day)

**Users:** Registrar, School Admin · **Screen:** `/publishing`

Before enlistment opens, the Registrar publishes the finalized schedule. A preview first shows what the publish will do (how many classes, faculty members and students will be notified). Publishing emails every assigned faculty member and confirmed student. The published schedule can be viewed **by class**, **by week** or **by day**, with day and cohort filters, which implements the distribution segments described by Gozali et al. (2022). Only a finalized schedule can be published.

> **Plate 4.32.** Schedule Publishing page — `chapter4-screenshots/fig4-31-publishing.png`
>
> ![Plate 4.32 Publishing](chapter4-screenshots/fig4-31-publishing.png)

---

## E. Student Subject Enlistment

### 32. Student Subject Enlistment with Real-Time Slot Availability

**Users:** Students · **Screen:** `/enlistment`

The enlistment portal gives students 24/7 online access to subject selection without visiting the registrar's office. **My plan for the term** lists exactly the subjects the student owes: their curriculum at their year level for the term, minus credited or passed subjects, plus failed subjects due for retake. For each subject, the student browses the published sections with day, time, room, faculty and **live seat counts**, and requests a seat. The server refuses a request, and names the reason, when:

- the student is not yet linked, confirmed and pre-authorized;
- a transferee's credit evaluation is not complete;
- enlistment is closed or the term is not in the *Subject enlistment* stage;
- the subject is not in the student's plan;
- a prerequisite has not been passed (co-requisites may be taken together);
- the section is full (maximum of **40 students**);
- the class overlaps another requested or approved class;
- the student already has a request for that subject; or
- the request would exceed the per-student unit ceiling.

A pending request can be cancelled, and the page shows when the student is **Enrolled for the term**, meaning every owed subject holds an approved seat.

> **Plate 4.33.** Subject Enlistment page with live seat counts — `chapter4-screenshots/fig4-32-subject-enlistment.png`
>
> ![Plate 4.33 Subject enlistment](chapter4-screenshots/fig4-32-subject-enlistment.png)

### 33. Enlistment Approval Workflow and Capacity Control

**Users:** Registrar (Academic Head and School Admin for capacity override) · **Screen:** `/approvals`

Seat requests go through the Registrar's approval queue. Requests can be approved or rejected one at a time or in bulk (a selection, a student's whole load, or the entire queue), and each request is re-checked against every rule, including prerequisites, at approval time. The student is notified by email and in-app notice. An approved seat can be dropped to release it. When a section is full, a capacity override can raise its cap up to the institutional limit and the smallest room it meets in; the override is audited. Seats are protected from double-booking under heavy load, and a database rule makes it impossible for a section to go over capacity (Gozali et al., 2022). A seat-count check finds and corrects any section whose stored count disagrees with its approved requests.

> **Plate 4.34.** Enlistment Approvals queue — `chapter4-screenshots/fig4-33-approvals.png`
>
> ![Plate 4.34 Approvals](chapter4-screenshots/fig4-33-approvals.png)

### 34. My Subjects and Certificate of Registration (COR)

**Users:** Students · **Screen:** `/my-subjects`

Students view the subjects their year level takes and download their own curriculum prospectus PDF (with credited subjects shaded for an evaluated transferee) and their **Certificate of Registration (COR)** PDF. The COR lists the approved subjects with schedule, room, faculty, total units, enrollment status, and an amendment flag on any class changed after publishing. After enlistment, the student proceeds to the institution's existing cashiering process for tuition payment.

> **Plate 4.35.** My Subjects page and Certificate of Registration — `chapter4-screenshots/fig4-34-my-subjects-cor.png`
>
> ![Plate 4.35 My Subjects and COR](chapter4-screenshots/fig4-34-my-subjects-cor.png)

### 35. My Schedule (Student and Faculty Timetable)

**Users:** Students, Faculty Members · **Screen:** `/schedule`

A read-only weekly timetable for the active semester, shown as a calendar and a day-by-day list. Faculty members see their assigned classes with per-section enrollment counts; students see the classes they hold approved seats in. Amended classes are flagged.

> **Plate 4.36.** My Schedule (faculty view) — `chapter4-screenshots/fig4-35-my-schedule.png`
>
> ![Plate 4.36 My schedule](chapter4-screenshots/fig4-35-my-schedule.png)

---

## F. Administration, Reports and Analytics

### 36. Semester-Aware Administrative Dashboard

**Users:** All users (role-specific) · **Screen:** `/`

The dashboard is the home page after sign-in and is different for each role. For staff, every figure is scoped to the **active semester** by default, with a semester selector, matching the semester-contextualized dashboards that administrators use most (Leite, 2025). It shows registration volume and status funnel, document completion rate, pre-authorization counts, enlistment statistics per section with fill percentage, room utilization, and faculty load distribution flagged as *Balanced*, *Above average*, *Below average*, *Overloaded* or *Unassigned*. Students instead see an enrollment journey stepper (link account → documents → clearance → transferee evaluation if any → enlistment), and faculty see a summary of their teaching week.

> **Plate 4.37.** Semester-Aware Administrative Dashboard — `chapter4-screenshots/fig4-36-dashboard.png`
>
> ![Plate 4.37 Dashboard](chapter4-screenshots/fig4-36-dashboard.png)

### 37. Scheduling Transparency Panel

**Users:** Academic Head, Registrar, School Admin · **Screen:** `/` (dashboard)

To make the engine's decisions visible (Gozali et al., 2022), the dashboard shows how many classes were placed by the CSP engine versus manual overrides, how many are published or amended, the hard rules every placement satisfies and the soft goals the engine optimizes, and a filterable table of every class with its subject, cohort, day and time, room, faculty, placement source and status.

> **Plate 4.38.** Scheduling Transparency Panel — `chapter4-screenshots/fig4-37-scheduling-transparency.png`
>
> ![Plate 4.38 Scheduling transparency](chapter4-screenshots/fig4-37-scheduling-transparency.png)

### 38. Reports and Analytics with Excel Export and Live Refresh

**Users:** Registrar, Academic Head, School Admin · **Screen:** `/reports`

The Reports page provides five semester-scoped reports, each exportable to Excel (.xlsx): **validated registrations**, **enlistment results**, **faculty load summary**, **room utilization**, and **document checklist completion**. These match the system outputs named in the Conceptual Framework. An open report refreshes automatically when the underlying data changes. The whole term's data can be exported in one workbook, the School Admin can export master data and parameters, and a room grid schedule reproduces the school's Class Scheduling Grid/Matrix.

> **Plate 4.39.** Reports and Analytics page — `chapter4-screenshots/fig4-38-reports.png`
>
> ![Plate 4.39 Reports](chapter4-screenshots/fig4-38-reports.png)

### 39. Room Utilization Analysis

**Users:** Registrar, Academic Head, School Admin · **Screen:** `/analytics/room-utilization`

Every room is ranked by the hours it is used against the institutional teaching window. Critically underutilized rooms are flagged to support room reallocation and resource planning, and the analysis can be exported to Excel.

> **Plate 4.40.** Room Utilization Analysis — `chapter4-screenshots/fig4-39-room-utilization.png`
>
> ![Plate 4.40 Room utilization](chapter4-screenshots/fig4-39-room-utilization.png)

### 40. Faculty Academic Load Reports (Confirmation of Faculty Loading)

**Users:** Registrar, Academic Head, School Admin · **Screen:** `/reports/faculty-load`

This report reproduces the school's own **Confirmation of Faculty Loading** form, one of the institutional documents analyzed in Chapter III. It can be produced per faculty member, consolidated for all members, or in bulk, as PDF with the program-head sign-off names. Each member's grid schedule, and an all-faculty grid-schedules workbook, can also be downloaded. Faculty can be searched by name or employee ID.

> **Plate 4.41.** Faculty Load Reports and Confirmation of Faculty Loading PDF — `chapter4-screenshots/fig4-40-faculty-load-reports.png`
>
> ![Plate 4.41 Faculty load reports](chapter4-screenshots/fig4-40-faculty-load-reports.png)

### 41. Automated Email and In-App Notifications

**Users:** All users · **Screens:** Bell icon, `/notifications`

SEN-GEN sends automated notifications for the enrollment and schedule events named in the Scope and Limitation. Emails are sent for registration and term-activation confirmations, document reminders, slot approvals and rejections, schedule publication, schedule amendments, temporary passwords, password resets, email confirmations, 2FA codes and survey invitations. The same events appear as in-app notices under the bell icon, where they can be marked read one at a time or all at once. Emails go through a retrying outbox, so a mail failure never loses data.

> **Plate 4.42.** Notifications bell and page — `chapter4-screenshots/fig4-41-notifications.png`
>
> ![Plate 4.42 Notifications](chapter4-screenshots/fig4-41-notifications.png)

### 42. Email Outbox Monitoring

**Users:** School Admin · **Screen:** `/outbox`

The outbox lists every queued email and whether it was delivered or permanently failed, answering the question "did that student get the email?". A single failed email, or all failures after a mail outage, can be retried.

> **Plate 4.43.** Email Outbox — `chapter4-screenshots/fig4-42-outbox.png`
>
> ![Plate 4.43 Outbox](chapter4-screenshots/fig4-42-outbox.png)

### 43. User Management

**Users:** Super Admin · **Screen:** `/users`

The Super Admin lists and searches accounts across all roles, creates accounts with any role, edits names, emails and roles, resets passwords, and deactivates or reactivates accounts. The last active administrator cannot be deactivated, and deactivating an account signs out its open sessions.

> **Plate 4.44.** User Management page — `chapter4-screenshots/fig4-43-user-management.png`
>
> ![Plate 4.44 User management](chapter4-screenshots/fig4-43-user-management.png)

### 44. System Parameters Configuration

**Users:** Super Admin · **Screen:** `/parameters`

System parameters let the institution change its rules without code changes, as listed among the Input data of the Conceptual Framework:

- **Enlistment governance:** section seat cap (default 40), enlistment open/closed switch, maximum units per student per term, and minimum section enrollment
- **Institution:** the campus name printed on official documents
- **Faculty-loading memo:** laboratory teaching-credit factor and the Program Head for each program
- **Scheduling engine budgets:** time and step limits for one generation run
- **Allowable time slots:** periods used by the engine and the board (a slot used by a published schedule cannot be changed)
- **Faculty load limits:** each member's maximum units

Lowering a value never silently rewrites records; for example, sections already above a lowered seat cap are listed back to the admin.

> **Plate 4.45.** System Parameters page — `chapter4-screenshots/fig4-44-system-parameters.png`
>
> ![Plate 4.45 System parameters](chapter4-screenshots/fig4-44-system-parameters.png)

### 45. Audit Trail

**Users:** School Admin · **Screen:** `/audit`

The audit trail is the accountability log named among the system outputs. Every data-changing action is recorded in the same database transaction as the change itself, newest first, with an action filter. It covers more than 64 action types, including logins and account changes; SIS, registrations, term activations, student numbers, pre-authorization and imports; requirements and checklists; academic setup and curriculum changes; faculty load; schedule generation, overrides, amendments, finalization and publishing; seat requests, approvals and capacity overrides; stage and parameter changes; exports; notifications; and survey activity.

> **Plate 4.46.** Audit Trail page — `chapter4-screenshots/fig4-45-audit-trail.png`
>
> ![Plate 4.46 Audit trail](chapter4-screenshots/fig4-45-audit-trail.png)

### 46. Personal Settings and Help & About

**Users:** All users · **Screens:** `/settings`, `/help`

Settings stores per-device preferences such as theme (light, dark or system), density (comfortable or compact), collapsed sidebar, accent color, text size, 12- or 24-hour time, and reduced motion. Help & About explains how enrollment works, who does what, frequently asked questions, and information about the system.

> **Plate 4.47.** Settings and Help & About pages — `chapter4-screenshots/fig4-46-settings-help.png`
>
> ![Plate 4.47 Settings and help](chapter4-screenshots/fig4-46-settings-help.png)
>
> *Help & About page* — `chapter4-screenshots/fig4-46b-help.png`
>
> ![Help & About page](chapter4-screenshots/fig4-46b-help.png)

### 47. Bug Report and Feedback with Resolution Notices

**Users:** All signed-in users (report); School Admin and Super Admin (triage) · **Screens:** `/feedback`, `/feedback-admin`

Every signed-in user can report a problem, suggest an improvement, or send other feedback from **Report a problem** in the user menu, which opens with the current page already filled in. A report records its kind (bug, suggestion or other), a title and description, the page and browser details, the impact of a problem (minor, major or blocking), and an optional screenshot. To prevent flooding, a user can send at most 10 reports an hour.

The reporter is thanked three ways: on screen, by an in-app notice, and by email, and receives a reference number (for example `FB-36DB6B04`) for following the report. The School Admin and Super Admin see new reports as a badge on **Bug reports & feedback** and triage them by status (new, in review, in progress, resolved or closed), reply to the reporter, and keep an internal note that the reporter never sees. Every status change or reply reaches the reporter's notifications and their **Your reports** list. When a report is resolved or closed, the reporter is also emailed with the outcome and a thank-you. Submissions and updates are written to the audit trail.

> **Plate 4.48.** Report a problem: (a) thank-you message; (b) feedback triage by the administrator; (c) status and reply shown to the reporter. `chapter4-screenshots/fig4-47-feedback.png`
>
> ![Plate 4.48 Bug reports and feedback](chapter4-screenshots/fig4-47-feedback.png)

### 48. ISO/IEC 25010 Evaluation Survey Module

**Users:** Super Admin (manage); students, faculty and staff (respond) · **Screens:** `/survey-recipients`, `/survey-admin`, `/survey`, `/survey/:token`

The last feature supports **Objective 3** of the study. The ISO 25010 questionnaire is built into SEN-GEN. The Super Admin chooses respondents (individually or by role), sends the survey as an in-app notice and/or an emailed single-use link, reminds those who have not answered, and opens or closes the collection window with a response goal. Respondents answer once, in English or Filipino, on a five-point Likert scale. The results page computes the overall weighted mean and the per-characteristic scores (functional suitability, performance efficiency, usability, reliability, maintainability and portability) with their verbal interpretation (4.50–5.00 Excellent, 3.50–4.49 Very Good, 2.50–3.49 Good, 1.50–2.49 Fair, 1.00–1.49 Poor), shows respondents' comments, and exports the raw responses to CSV.

> **Plate 4.49.** ISO/IEC 25010 Survey: (a) results page; (b) questionnaire. `chapter4-screenshots/fig4-48-iso-survey.png`
>
> ![Plate 4.49 ISO 25010 survey](chapter4-screenshots/fig4-48-iso-survey.png)

---

## Mapping to the modules named in Chapter I (Scope and Limitation)

| Module in Chapter I | Features in this chapter |
|---|---|
| Document submission and requirements checklist | 13, 14 |
| Digital Student Information Sheet (SIS) registration | 7, 8, 9, 10, 11, 12 |
| Student pre-enrollment portal with ETL-based .xlsx import | 18, 19 |
| Generative class scheduling (CSP) | 27, 28 |
| Student subject enlistment with real-time slot availability (max. 40 per section) | 32, 33, 34 |
| Faculty assignment, manual override, load validation and conflict detection | 26, 29, 30 |
| Semester-aware administrative dashboard | 36, 37 |
| Automated email notifications | 41, 42 |
| Schedule publishing and distribution by week, day and class | 31, 35 |
| User management with role-based access control | 1–5, 43 |
| Reports (registrations, enlistment, faculty load, room utilization, document completion) | 38, 39, 40 |
| Accountability logs (Conceptual Framework output) | 45 |
| ISO 25010 evaluation (Objective 3) | 48 |

Feature 47 (bug reports and feedback) was added during development. It does not map to a module named in Chapter I; it gives users a direct channel for reporting problems and suggesting improvements, and keeps them informed until the report is closed.

## Features outside the scope (for Chapter 5 limitations)

- **Tuition payment and assessment.** Stage 4 of enrollment stays with the cashier.
- **Grades.** Only passed, failed or dropped results are recorded; grades stay in the student-records system.
- **Document upload.** Papers are handed in person and recorded on the checklist.
- **Machine learning or predictive scheduling.** The engine is deterministic and rule-based.
- **Official student number issuance.** Numbers come from the separate student-records system and are only recorded in SEN-GEN.
- **Multi-campus integration, external government portals (such as the TESDA Registry), and apply.sti.edu integration.**
