# SEN-GEN Testing Checklist

A checklist for testing SEN-GEN by hand, one use case at a time. It covers every use case in
`../usecasedescription.md`, the functions added in versions 2.0 and 2.1, and the OJT and Clearance test cases in
`../SENGEN-OJT-and-Clearance-Test-Cases.md`.

## How to use it

- Tick a box (`- [x]`) when the result matches the **→ expected** part.
- When it does not, leave the box empty, write `FAIL:` and what happened on the line under it, and add a row to
  the **Problems found** table at the end.
- Write `SKIP:` and the reason when a check cannot be done, for example when an email server is not set up.
- Work through the parts in order. They follow the enrollment cycle, so each part leaves the data the next one needs.
- Test on a **copy** of the database or a test server, never on the school's live data.
- Results of the checks run by Claude on Dec 21, 2026 are in `Automated-Test-Results-2026-12-21.md` in this folder. Boxes Claude ticked end in _(Claude, Dec 21)_; a line "Partly checked by Claude" under an open box says what is still left for you.
- Turn on **Settings → Striped table rows** for some of the checks, and test both light and dark theme.

| | |
|---|---|
| Tester | |
| Version tested (Help & about) | |
| Server / address | |
| Date started | |
| Date finished | |

### Accounts you need

One account for each role: **Super Admin, School Admin, Academic Head, Registrar, Admission Officer, Cashier,
Faculty Member**, and at least **four students**:

| Student | Used for |
|---|---|
| A: new student, ITP | The regular path, from the SIS to the COR |
| B: transferee | Credit evaluation and the irregular path |
| C: returning student | Term activation and a failed subject |
| D: any | Duplicates, rejections and things that must be refused |

Keep the passwords out of this file.

### Before you start

- [x] A school year and its two semesters exist, and one semester is **active**. _(Claude, Dec 22)_
  - Dec 22: AY 2026-2027 with two semesters, the First Semester active.
- [x] Buildings and rooms exist, including a computer lab. _(Claude, Dec 22)_
  - Dec 22: 8 rooms, among them a computer laboratory and a kitchen laboratory.
- [x] Each program has a curriculum with subjects for year 1 and year 2, and at least one prerequisite. _(Claude, Dec 22)_
  - Dec 22: HRA, HRS and ITP each have year 1 and year 2 subjects; 39 prerequisites.
- [ ] Class sections (blocks) exist for the active term, for example ITP 1-A and ITP 1-B.
  - Partly checked by Claude, Dec 22: this term has blocks for BSCS (3) and BSIT (2) only; ITP classes exist without an ITP block.
- [x] Faculty members exist and have a load for the active term. _(Claude, Dec 22)_
  - Dec 22: 6 teachers with 26 loads.
- [ ] The Email outbox page opens. Note whether real email is sent; if not, check the outbox instead of an inbox.
  - Partly checked by Claude, Dec 22: the page opens; this copy has no mail server, so the checks read the outbox.

---

## 1. Every signed-in user

### ALL-01 Sign in
- [x] Sign in with a correct email and password → the dashboard for that role opens. _(Claude, Dec 21)_
- [x] Sign in with a wrong password → "invalid email or password", without saying which part is wrong. _(Claude, Dec 21)_
- [x] Sign in to a deactivated account → refused. _(Claude, Dec 21)_
- [x] Enter the wrong password 5 times on one account → the account is locked for 15 minutes, even with the right password; the message says so. _(Claude, Dec 21)_
- [x] More than 20 sign-in attempts in a minute from one computer → you are told to wait. _(Claude, Dec 22)_
  - Dec 22: the 21st attempt is refused (429) and the sign-in page says "Too many attempts. Wait a moment and try again.", even for the right password.
- [x] With two-factor sign-in on: a code is emailed; a wrong code is refused; a new code can be asked for. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: when mail could not be sent, the page still said the code was emailed, and turning two-step on said a code was sent. Now it says it could not be emailed and to try again. The emailed code, a wrong code and a new code are checked by server tests.
- [x] Sign in with a temporary password → you must change it before any other page opens. _(Claude, Dec 21)_
- [x] Audit trail shows the successful and the failed sign-in. _(Claude, Dec 21)_

### ALL-02 Recover a forgotten password
- [x] Forgot password? with a real email and with an unknown one → the same message for both. _(Claude, Dec 21)_
- [ ] Open the emailed link and set a new password → you can sign in with it.
  - Partly checked by Claude, Dec 21: the reset link works and you can sign in with the new password; a wrong link is refused, and an unknown email gets the same answer as a known one. (No mail server on the copy, so the email itself was not seen.)
- [x] Open the same link again → refused as used. _(Claude, Dec 21)_
- [x] Try a password of 7 characters, and one with no digit → refused with the rule. _(Claude, Dec 21)_

### ALL-03 Manage own profile
- [x] Change your name → saved, shown in the top bar. _(Claude, Dec 21)_
- [x] Change your password (current + new) → the old one no longer works. _(Claude, Dec 21)_
- [x] Ask for an email change → a link goes to the **new** address; the email changes only after it is opened. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: the page said the link was sent even when mail failed. The link and the change only after it is opened are checked by a server test.
- [x] Ask for an email already used by another account → refused. _(Claude, Dec 21)_
- [x] Turn two-factor sign-in on and off. _(Claude, Dec 21)_
- [x] As a student: the **Student record** card shows the official number, program and year level, and cannot be edited. _(Claude, Dec 21)_
- [x] Sign in on a second browser, then change your password in the first → the second browser is signed out ("Your password was changed"). _(Claude, Dec 21)_

### ALL-04 Notifications
- [x] The bell shows a number when something new arrives (wait up to a minute). _(Claude, Dec 22)_
  - Dec 22: 0 → 1 without a reload.
- [x] Open a notice → its link opens the right page. _(Claude, Dec 22)_
- [x] Mark one, then all, as read → the number goes to zero. _(Claude, Dec 21)_

### ALL-05 Dashboard and enrollment stage
- [x] Each role sees its own dashboard: staff figures, a student's steps, a faculty member's week. _(Claude, Dec 22)_
- [x] The enrollment stage at the top is the same for every role. _(Claude, Dec 22)_
- [x] Staff: **Your work today** lists each queue that has work, with a count and a link. _(Claude, Dec 22)_
- [x] Open each link → the page opens already filtered, and the number of rows matches the count. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: "transferees to evaluate" opened every evaluation (5 rows for a count of 2); it now opens the new *Not completed* view.
- [x] A role with nothing waiting sees no empty list. _(Claude, Dec 21)_

### ALL-06 Settings and help
- [x] Switch light / dark theme → every card, table, dialog and form follows; nothing stays bright white in dark theme. _(Claude, Dec 22)_
  - Dec 22: the registration drawer, Edit details fields, and the Shift course dialog and its select are dark too.
- [x] Change density, motion, 12/24-hour time and table stripes → each takes effect at once and stays after a reload. _(Claude, Dec 22)_
- [x] Help & about: the steps, the roles and the questions match what the system does. _(Claude, Dec 23)_
  - Fixed by Claude, Dec 23: the register step said nothing of the student number and the later Student ID; the papers were not named; the School Admin's clearance approval was missing and OJT Monitoring was not said to be the Academic Head's, the coordinators' and the Super Admin's; shifting course, the OJT and Clearance overviews and more reasons a slot cannot be requested were not explained.
- [x] Help & about → What's new lists this version's changes. Students see no *Staff* section. _(Claude, Dec 21)_

### ALL-07 Evaluation survey
- [x] Open the survey link from the email without signing in → the survey opens. _(Claude, Dec 22)_
  - Dec 22: the emailed link opens the survey signed out; opening it again after answering shows the thank-you page, not the survey.
- [x] Switch English / Filipino, rate every item, add a comment, submit → thanked. _(Claude, Dec 22)_
  - Dec 22: all 11 items show English and Filipino together; rated, commented and thanked ("Thank you! · Salamat!").
- [x] Open the same link again → "already answered". _(Claude, Dec 21)_

### ALL-08 Sign out
- [x] Sign out → the sign-in page; the Back button does not show the old page's data. _(Claude, Dec 21)_

### Across every page (check as you go)
- [x] Type into a form, then click outside it or press Escape → it asks before throwing away what you typed. _(Claude, Dec 21)_
- [x] With a dialog open on top of a form, Escape closes only the dialog. _(Claude, Dec 21)_
- [x] Leave a long form (the SIS) with unsaved changes → the browser asks first. _(Claude, Dec 21)_
- [x] Tables can be sorted by clicking a heading, and show pages of rows. _(Claude, Dec 21)_
- [x] Rows that open a record can be reached with Tab and opened with Enter. _(Claude, Dec 21)_
- [x] On a phone-sized screen (about 390 px wide), no page scrolls sideways and every button can be pressed. _(Claude, Dec 22)_
  - Dec 22: 14 pages (8 of a student, 6 of the Registrar), 134 buttons, none off screen or covered, no sideways scroll.

---

## 2. Guest (no account)

### Landing page
- [x] Open the site signed out → the student landing page; Sign in leads to `/login`. _(Claude, Dec 21)_
- [x] The sample schedule on the landing page flags an overlap when a class is moved onto another. _(Claude, Dec 22)_
  - Dec 22: "1 conflict: GE 1 overlaps CC 101 on Wednesday"; Reset clears it.

### GST-01 Submit the Student Information Sheet (stage: Registration or Document submission)
- [x] Every text field turns to capital letters as you type. _(Claude, Dec 21)_
- [x] The address picker: province → city → barangay, each list depends on the one before. _(Claude, Dec 21)_
- [x] Submit without opening, reading and accepting the terms → refused, with "You must read and accept the terms and conditions to register." (Submit is not disabled; it says why.) _(Claude, Dec 21)_
- [x] Submit with required fields empty, a bad email and a bad date → each field says what is wrong; nothing is saved. _(Claude, Dec 21)_
- [ ] Submit a complete form → a registration number is shown; an email has the login and a temporary password.
  - Partly checked by Claude, Dec 22: Fixed by Claude, Dec 22: the page said "A confirmation email is on its way" even when no email went, and the login email was never reported. Now it says when an email could not be sent and, if the sign-in details did not go, to ask the Admission Office. Checked by a server test; the form itself was not submitted on the page.
- [x] Submit again with the same email → "This email is already registered to the system." _(Claude, Dec 21)_
- [x] Submit a second form with the same name and birth date (student D) → saved. (The Registrar's page no longer tags it as a possible duplicate: FR-SIS-14 was withdrawn.) _(Claude, Dec 21)_
- [x] Set the stage to Preparation or Enrollment closed and open the form → it refuses and says why. _(Claude, Dec 21)_

### GST-02 Request term activation (window open)
- [x] Student C enters the official student number and last name → the term and the year level are shown. _(Claude, Dec 21)_
- [x] Confirm → "pending". _(Claude, Dec 21)_
- [x] Ask again for the same term → told it is already pending. _(Claude, Dec 21)_
- [x] A wrong number or last name → "record not found". _(Claude, Dec 21)_
- [x] Close the window (REG-14) and try → refused with a plain message. _(Claude, Dec 21)_

---

## 3. Student, before enlistment

### STU-01 Change the temporary password
- [x] First sign-in with the emailed password → the change-password page; nothing else opens until it is done. _(Claude, Dec 22)_
  - Dec 22: the page shows "Set your password", also when another address is typed, and the server refuses other calls (403) until it is done.
- [x] Set a new password → the dashboard opens; the temporary password no longer works. _(Claude, Dec 21)_

### STU-02 Link the account to a student record
- [x] On an account not linked yet: Document requirements → claim card → wrong date of birth → refused without saying which fact is wrong. _(Claude, Dec 22)_
  - Dec 22: a wrong date and a wrong email get the same message; nothing is linked.
- [x] Right number and date of birth → linked. _(Claude, Dec 21)_
- [x] Try to link a record already linked to another account → refused. _(Claude, Dec 21)_

### STU-03 View and correct own SIS
- [x] My SIS before confirmation: correct the mobile number and the address → saved. _(Claude, Dec 22)_
- [x] Program, student type and email cannot be changed by the student. _(Claude, Dec 21)_
- [x] After the Registrar confirms: the student can still correct the same fields (FR-SIS-13). Only a rejected SIS is locked. _(Claude, Dec 22)_

### STU-04 Track document requirements
- [x] The list shows only the papers for the student's program and type, each with its status. _(Claude, Dec 21)_
- [x] Papers needed for clearing to enlist are marked. _(Claude, Dec 22)_
- [x] ITP students are not asked for the health papers. _(Claude, Dec 21)_

### STU-05 Follow the enrollment journey
- [x] The dashboard steps match where the student is, and the current step says what is still needed. _(Claude, Dec 22)_
- [x] A transferee has the extra step "Get your credits evaluated"; a new student does not. _(Claude, Dec 22)_

### STU-06 My subjects
- [x] My subjects shows this term's subjects: the curriculum, year and term, with back subjects and repeats, without what is passed or credited (STU-06). _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: the page had only the two PDF buttons; it now lists this term's subjects with their status.
- [x] Download the prospectus PDF → it opens and matches. _(Claude, Dec 22)_
  - Dec 22: it holds the student's year of the curriculum, with units, lecture/lab hours and prerequisites.

---

## 4. Admission Officer

### ADM-01 Requirements catalog
- [x] Manage requirements: add a requirement for one program and new students only → only those checklists get it. _(Claude, Dec 21)_
- [x] Rename, reorder, mark "required for pre-authorization", allow a certificate of grades. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: there was no way to reorder; ↑ and ↓ buttons now move a requirement one place, and the move is audited.
- [x] Archive one → it leaves new checklists; old checklists keep their history. _(Claude, Dec 21)_
- [x] Import a checklist from .xlsx or .csv → students are matched by Student ID first, then by name; unmatched rows are listed. _(Claude, Dec 23)_
  - Dec 23: a row with only the Student ID matched by Student ID, a row with only the name matched by name, and the preview saved nothing. The registration number is tried before the Student ID. Dec 21: an unknown name is listed and left out.
- [x] Export the checklists → the file opens in Excel. _(Claude, Dec 21)_

### ADM-02 Record document submissions
- [x] Open a student and set papers to original / photocopy / certificate of grades → saved, and the student sees it. _(Claude, Dec 21)_
- [x] Choose a status the requirement does not accept → refused. _(Claude, Dec 21)_
- [x] **Mark all received** on a student with missing papers → one confirmation, then every missing paper is recorded at once. _(Claude, Dec 22)_
  - Dec 22: the dialog names the student and the papers; all six papers were then recorded.
- [x] Papers that do not apply to the student are not changed by Mark all received. _(Claude, Dec 22)_
  - Dec 22: a transferee-only paper (Honorable Dismissal) on a new student, and the health papers ITP does not ask for, stayed Not submitted; the rest were recorded.
- [x] The dashboard completion rate goes up. _(Claude, Dec 22)_

### ADM-03 Document reminders
- [x] Remind one student → an email naming only the papers that student is missing. _(Claude, Dec 22)_
  - Dec 22: one email to that student, naming only Form 138 and Form 137, the papers that apply and are missing.
- [x] Remind every incomplete student → one email each, in the outbox. _(Claude, Dec 21)_

### ADM-04 Official student number
- [x] Assign a number to one student → shown on their record card. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: the number was saved but no student page showed it; it now shows as Student ID on Document requirements, My subjects and the dashboard.
- [x] Assign a number already used by another student → refused. _(Claude, Dec 21)_
- [x] **Import from Excel**: preview first → nothing changes until you confirm. _(Claude, Dec 21)_
- [x] Confirm the import → new numbers saved; a student who already has a different number is left as is and listed. _(Claude, Dec 21)_
- [x] Rows that cannot be matched, or match two students, are listed with the reason. _(Claude, Dec 21)_

### ADM-05 Validate a term activation
- [x] Open Term activations → student C's request with the year level they will enter. _(Claude, Dec 21)_
- [x] Approve it → the student is active for the term and gets an email; the year level is updated. _(Claude, Dec 22)_
  - Dec 22: Validated, year level 2. This approval sends its email at once, not through the outbox.
- [x] Approve another with a changed year level → saved, and the change is in the audit trail. _(Claude, Dec 21)_
- [x] Reject one with a reason → the student is told. _(Claude, Dec 22)_
- [x] Reject a term activation, then press Cancel in the reason box → not rejected. _(Claude, Dec 21)_
- [x] **Select several → Approve**: the ones whose declared year level differs are left for you, one by one, with the reason. _(Claude, Dec 21)_

### ADM-06 Pre-authorize (also the Registrar)
- [x] Pre-authorization lists each student as Ready or Blocked, with what blocks them. _(Claude, Dec 21)_
- [x] Clear a Ready student → their Subject enlistment opens. _(Claude, Dec 21)_
- [x] Try a Blocked one → refused, naming the missing paper or the unconfirmed SIS. _(Claude, Dec 21)_
- [x] **Select all on this page → clear** → only Ready students are cleared; the rest are named with the reason. _(Claude, Dec 21)_
- [x] Revoke a clearance → the student cannot enlist again; the audit trail has it. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: Revoke acted at once; it now asks first. After revoking, a request is refused (403 "not yet cleared") and the audit trail has it.
- [x] With **Clear students for enlistment automatically** on (System parameters): a student is cleared as soon as the SIS is confirmed and the required papers are recorded. _(Claude, Dec 21)_
- [x] A student whose clearance was revoked is **not** cleared again automatically. _(Claude, Dec 21)_
- [x] With the switch off: nobody is cleared without a person. _(Claude, Dec 21)_

### ADM-07 / ADM-08
- [ ] Transferee evaluation: see REG-04.
- [x] Curriculum prospectus: download one program and year → a PDF with the right subjects. _(Claude, Dec 22)_

---

## 5. Registrar

### REG-01 Confirm SIS registrations
- [x] Registration (SIS) shows this term's queue; a search finds older terms too. _(Claude, Dec 22)_
  - Dec 22. A returning student activated for this term keeps last term's SIS, so they are found only by search.
- [x] Open a registration, correct the program, student type and email → saved; the checklist follows the new program. _(Claude, Dec 22)_
  - Dec 22: ITP Freshman → HRS Transferee with a new email; the checklist gained Honorable Dismissal and the transcript.
  - FAIL (Claude, Dec 21): the program and student type could not be changed by anyone after the SIS was sent.
  - Fixed by Claude, Dec 22 (problem 2), following use case REG-01: the Registrar's **Edit details** now has Program and Student type. The checklist gains the papers the new program or type asks for. A program change is refused while the student has classes requested or enlisted. A completed credit evaluation must be reopened first, and an unfinished one is cleared. Checked by server tests; try it on the page.
- [x] Confirm → the student gets an email. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: Confirm sent no email; it now sends "SIS Registration Confirmed".
- [x] Reject student D's duplicate (one click, no reason is asked) → hidden from the queue; "View rejected" shows it, and Restore sends it back for review. _(Claude, Dec 21)_
- [x] **Select several → Confirm**: records with the same name and birth date as another are skipped and named. _(Claude, Dec 21)_

### REG-02 Pre-enrollment import
- [x] Download the template, fill in 5 rows with 1 bad row and 1 duplicate, upload → a row-by-row report; good rows are loaded. _(Claude, Dec 21)_
- [x] Upload the same file again → nothing new is created. _(Claude, Dec 23)_
  - Dec 23: uploaded twice: the second time reports 2 unchanged and adds nothing (12 records before and after).

### REG-04 Evaluate a transferee (student B)
- [x] Open the transferee → the curriculum in terms, every subject undecided. _(Claude, Dec 21)_
- [x] Mark some Credited (with the old school's subject and grade) and some To take; **Credit all** and **All to take** work on a block. _(Claude, Dec 22)_
- [x] Save → "In progress"; leave and come back → decisions kept. _(Claude, Dec 21)_
- [x] Complete with a subject undecided → refused, naming it. _(Claude, Dec 21)_
- [x] Complete → a year level is suggested from the credited units; change it → saved. _(Claude, Dec 21)_
- [x] The student is notified and can now enlist. Download the evaluation PDF. _(Claude, Dec 22)_
  - Dec 22: the PDF lists the credited subjects, the remaining load (47 units) and the year level (2nd year).
- [x] Reopen → the student cannot enlist until it is completed again. _(Claude, Dec 21)_

### REG-05 Publish the schedule
- [x] Before the Academic Head finalizes: publishing is refused. _(Claude, Dec 21)_
- [x] After: the preview shows the classes, faculty and students to be told; confirm → published, emails in the outbox. _(Claude, Dec 21)_
- [x] View the schedule by class, by week and by day, and print each. _(Claude, Dec 23)_
  - Fixed by Claude, Dec 23: printing showed the sidebar, top bar and page buttons, and only the 50 rows on screen; "By week" listed a day's classes out of time order. Now a printout is the page alone with every row (56 of 56), in time order. Checked in Chrome's print view; not printed on paper.

### REG-06 Decide seat requests
- [x] Enlistment approvals shows this term's requests; filter and sort by student, subject and seats left. _(Claude, Dec 22)_
  - Dec 22: sorting by student and by seats left works both ways (seats sort by seats left).
- [x] Approve one → the student's schedule shows the class; the seat count goes up by one. _(Claude, Dec 22)_
- [x] Reject one with a reason, and one without (the reason is optional) → the student is told by email and bell, with the reason when one was given. _(Claude, Dec 22)_
  - Dec 22: "Slot Request Update" emails and "Seat request declined" bell notices, with the reason only when one was given.
- [x] Reject a seat request, then press Back in the reason box → not rejected. _(Claude, Dec 21)_
- [x] Approve a student's whole load, a selection, and the whole queue → each request is checked; full sections and overlaps are skipped with the reason. _(Claude, Dec 22)_
  - Dec 22: a selection of 3 → 1 approved; "ITP-1A-GEDC1001 is full (1 seats)" and "would give the student overlapping classes" listed as skipped.
- [x] Two staff approve the last seat at the same time → only one gets it. _(Claude, Dec 21)_

### REG-07 Raise a section's seat cap
- [x] Raise a full section's cap with a reason → the waiting request can be approved. _(Claude, Dec 21)_
- [x] Below the seats already taken → refused. _(Claude, Dec 21)_
- [x] Above 40, or above the smallest room it meets in → refused for the Academic Head; the Registrar can go past with a reason and it is marked *Override*. _(Claude, Dec 22)_
  - Dec 22: the Academic Head is refused past 40; the Registrar is warned, gives a reason, and the section shows *Override*.

### REG-08 Release a seat
- [x] Drop a student's approved seat with a reason → seat returned; the student is told. _(Claude, Dec 21)_

### REG-09 Seat counts
- [x] When a section's count does not match its approved seats, it is listed; correct it → the numbers match. _(Claude, Dec 21)_

### REG-11 Enrollment status and COR
- [x] Each student shows Enrolled, Partly enlisted or Not enlisted. _(Claude, Dec 21)_
- [x] Download a student's COR → their subjects, sections, schedule and status for this term. _(Claude, Dec 22)_

### REG-12 Reports
- [x] Open each report for the active term: registrations, enlistment, document completion, room use, faculty load. _(Claude, Dec 21)_
- [x] Export each to .xlsx, and the whole semester bundle → the files open. _(Claude, Dec 21)_
- [x] A report open on one computer updates when a seat is approved on another. _(Claude, Dec 22)_
  - Dec 22: Enlistment results open as the Registrar; a seat approved elsewhere changed ITP-1A-NSTP1007 from 1 to 2 seats (2.5% → 5%) without a reload.

### REG-13 Academic records
- [x] Open student C's sheet → their curriculum; mark subjects Passed / Failed / Dropped and save. _(Claude, Dec 21)_
- [x] The Academic Head can open a sheet but not save it (FR-ENL-15: the Registrar maintains the records). _(Claude, Dec 22)_
  - Dec 22: the sheet opens with "The Registrar keeps these records"; a save is refused (403).
  - FAIL (Claude, Dec 21): the Academic Head could save a sheet.
  - Fixed by Claude, Dec 22 (problem 3), following use cases REG-13 and AH-14 (the Academic Head can view): the Academic Head's sheet is read-only, with no import or close-term card, and the server refuses their saves, imports and term closing. Checked by server tests; try it on the page.
- [x] Import results from .xlsx → added and updated rows are reported; a bad row does not stop the good ones. _(Claude, Dec 21)_
- [x] Import a row for a subject code used by several programs (NSTP, GEDC) → it goes to the student's own subject. _(Claude, Dec 22)_
  - Dec 22: NSTP1007 went to the ITP student's own subject.
- [x] Import the same file again with one verdict changed → that row is updated, not duplicated. _(Claude, Dec 22)_
  - Dec 22: the row is reported Updated, still one row.

### Close the term (FR-ENL-23)
- [x] With **Let the Registrar close a term** off → the card is not shown, and the server refuses. _(Claude, Dec 22)_
  - Dec 22: the card is hidden; the server answers 409 "Closing a term is turned off".
- [x] Turn it on, open the card while the term is still enlisting → refused: "Move the term to Enrollment closed first." _(Claude, Dec 21)_
- [x] Set the stage to Enrollment closed → the preview counts what will be recorded as Passed, what is already on file, and OJT left out. _(Claude, Dec 21)_
- [x] Record → every approved subject with no result is Passed. Results already on file are unchanged. _(Claude, Dec 21)_
- [x] Change one to Failed by hand and one to Dropped by Excel import → both stay. _(Claude, Dec 23)_
  - Dec 23: server test: after the term is closed, one result changed to Failed by hand and one to Dropped by an Excel import; closing again passes none and both stay.
- [x] Open the card again → "Nothing left to record". _(Claude, Dec 21)_

### REG-14 Term-activation window
- [x] Close the window → GST-02 refuses; pending requests can still be approved. _(Claude, Dec 21)_
- [x] Open it → GST-02 works again. Both are in the audit trail. _(Claude, Dec 21)_

### REG-15 Shift a student to another course (FR-SIS-22)
Use a confirmed student with results on file, for example student A after REG-13.
- [x] Edit details → change their Program → refused: "has results on file … Use Shift course instead". _(Claude, Dec 22)_
  - Dec 22: by a server test; the message points to Shift course.
- [x] **Shift course** → pick the new course and the term → the preview lists the subjects that carry over (same subject or same code, such as GE and NSTP), with where each came from. _(Claude, Dec 22)_
  - Dec 22: the preview lists GEDC1001 and NSTP1007 as carried over, with where they came from, and not STIC1001.
- [x] A student with a class requested or enlisted this term → the preview says to cancel or drop it first, and Shift course stays disabled. _(Claude, Dec 22)_
- [x] Shift with a reason → the record shows the new program and "Shifted from …"; the checklist gains the papers of the new course. _(Claude, Dec 22)_
  - Dec 22: the drawer shows "SHIFTED FROM ITP"; the new papers are checked by a server test.
- [x] Evaluate transferee lists the student as "Shiftee from …"; the carried-over subjects are already Credited; decide the rest and complete → the year level follows. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: saving the sheet failed (server error) the first time the Registrar added the other subjects; it saves now. Completed: 6 units credited, the rest carried as the load.
- [x] Before it is completed, the student cannot enlist and is told why; their dashboard shows "Get your credits evaluated". After it, they are labeled irregular and enlist in the new course's subjects. _(Claude, Dec 22)_
  - Dec 22: before, the request is refused with "The Registrar has not finished deciding which of your ITP subjects count in HRS" and the dashboard says "Get your credits evaluated"; after, "Irregular student" with the HRS subjects.
- [x] The student and the offices got a bell notice; the audit trail has the shift with the reason; their old results are still on Academic records. _(Claude, Dec 22)_
  - Dec 22: "You are now in HRS" for the student and "A student shifted course" for the offices; the audit entry has the reason; the ITP results are still on file.
- [x] The Admission Officer does not see Shift course. _(Claude, Dec 22)_

---

## 6. Academic Head

### AH-01 Curricula and subjects
- [x] Create a curriculum with its effective school years; a second one of the same program for the same year → refused. _(Claude, Dec 21)_
- [ ] Add subjects with units, year, term, delivery (lecture / lab / both), hours, lab room kind and prerequisites.
- [x] A duplicate code in the same curriculum → refused. _(Claude, Dec 21)_
- [x] Delete a subject used by a section → refused. _(Claude, Dec 21)_

### AH-02 Class sections
- [ ] Create ITP 1-A and 1-B for the active term → they appear in Faculty load and on the board.
  - Partly checked by Claude, Dec 22: created on the page with the curriculum chosen; Faculty load offers them (20 subject × block pairs) and the board lists them. Dec 21: a second with the same name is refused; an unused one can be deleted.

### AH-03 Faculty load
- [x] Assign load: tick subject × block pairs; the footer shows units against the ceiling. _(Claude, Dec 22)_
  - Dec 22: "11 / 40 units".
- [x] Go over the ceiling → Save is disabled. _(Claude, Dec 22)_
  - Dec 22: "14 / 12" with the over-ceiling message.
- [x] A pair held by another teacher shows who holds it. _(Claude, Dec 22)_
  - Dec 22: "Faculty Member 2 · BSCS 1-A", not clickable.
- [x] **Copy last year's load** → a preview of what will be added, what is already assigned and what cannot be copied (with the reason); Copy → added, and no class has two teachers. _(Claude, Dec 22)_
  - Dec 22: the preview showed what will be added and what is already assigned; Copy added 3; no class got two teachers.

### AH-04 Time preferences
- [ ] Set a teacher's preferred times → the generated schedule follows them where it can.
  - Partly checked by Claude, Dec 21: preferred times are saved, and a window that ends before it starts is refused; whether the schedule follows them was not checked.

### AH-05 Generate the schedule
- [x] Generate → a schedule with no room, teacher or block overlap; labs in labs; the score and arrangement number shown. _(Claude, Dec 21)_
- [x] Generate again with the same arrangement number → the same schedule. _(Claude, Dec 21)_
- [x] Generate when a schedule is already published → it asks first and says what will be replaced. _(Claude, Dec 21)_
- [x] A co-requisite not offered to a block → refused with the reason. _(Claude, Dec 23)_
  - Dec 23: server test: generating with a block offered a subject but not its same-term co-requisite is refused with "Block … is offered … but not its same-term co-requisite … add a … section for that block", and nothing is placed.

### AH-06 Adjust the schedule by hand
- [ ] On the board, drag a subject from the pool, move and resize a class, pick a room.
  - Partly checked by Claude, Dec 21: moving a class onto a room already in use, or to a Sunday, is refused with the reason; dragging on the page was not tried.
- [x] Move a class onto a room or teacher already in use → refused with the reason. _(Claude, Dec 22)_
  - Dec 22: on the board, dragging a class onto a booked time is refused with "AVR is already booked Monday 08:00–11:00 (ITP 1-A · CITE1001)".
- [x] The hours tracker shows plotted against required hours. _(Claude, Dec 22)_

### AH-07 Finalize or reopen
- [x] Finalize → the board and generator are locked; Reopen → editable again. _(Claude, Dec 21)_
- [x] A room or teacher booked twice in the draft → Finalize and Publish are refused, and the message names each clash. _(Claude, Dec 23)_
  - Dec 23: server test. By hand: the local database has 13 such clashes among classes already published in July; they do not block a new draft, and are moved apart on the board.

### AH-08 Enrollment stage
- [x] Advance the stage one step at a time → every role sees the change; the SIS and enlistment open and close with it. _(Claude, Dec 21)_
- [x] Set an earlier stage to correct a mistake → allowed and audited. _(Claude, Dec 21)_

### AH-09 Amend a published class
- [x] Move a published class → a warning first; then the teacher and every student with a seat are told "moved from … to …". _(Claude, Dec 22)_
  - Dec 22: dragging a published class first asks "This class is already published … Moving it now sends them all a schedule-change notice". The notices were checked on Dec 21.
- [x] The class is marked amended on My schedule and on the COR. _(Claude, Dec 21)_

### AH-10 Load and transparency
- [ ] Dashboard load bars show Balanced / Above / Below average / Overloaded / Unassigned correctly.
  - Partly checked by Claude, Dec 22: the bars show Balanced and Above; this data has no Below average, Overloaded or Unassigned teacher.
- [x] The transparency panel says which rules and preferences placed a class. _(Claude, Dec 22)_

### AH-12 Faculty loading and room reports
- [x] Search a teacher; download the Confirmation of Faculty Loading, the consolidated loading, block grids, room use and the bulk ZIP. _(Claude, Dec 21)_

### AH-13 User accounts (Super Admin only, FR-AUTH-07)
- [x] The Academic Head does not see User management, and the server refuses them. Test the accounts themselves in part 10. _(Claude, Dec 21)_

---

## 7. Student enlistment

Set the stage to **Subject enlistment** and turn the enlistment switch on. Student A is cleared; student B is
evaluated; student C has a failed subject on record.

### Recommended subjects (FR-ENL-24)
- [x] Student A opens Subject enlistment → "Your recommended subjects" with their program, year and term. _(Claude, Dec 22)_
- [x] Each subject says why it is there, for example "1st year, First Semester of your curriculum". _(Claude, Dec 22)_
- [x] Each subject has one class with its day, time and room, and no two recommended classes overlap. _(Claude, Dec 22)_
- [x] "See your whole curriculum" opens My subjects. _(Claude, Dec 22)_
- [x] Choose another **Preferred block** → the classes change to that block where they fit. _(Claude, Dec 22)_
- [x] A subject with no published class says "No class yet"; a full one says "Full"; an overlapping one names the subject it clashes with. _(Claude, Dec 22)_
- [x] Student C: the failed subject is listed as "Take again"; a subject that needs it says "Pass … first" and has no button. _(Claude, Dec 22)_
- [x] A subject from an earlier term with no result on record is named under "No result on your record". _(Claude, Dec 22)_
- [x] Before the student is cleared: the list shows, but the buttons are disabled and the reasons are listed above. _(Claude, Dec 22)_

### Regular or irregular (FR-ENL-25)
- [x] Student A is labeled **Regular student**. _(Claude, Dec 22)_
- [x] Student B (transferee) is labeled **Irregular student** with the credited subjects and units. _(Claude, Dec 22)_
- [x] Student B before the evaluation is completed → no list, only "Your list appears here once the Registrar finishes the evaluation." _(Claude, Dec 21)_
- [x] Student B after → subjects not credited from an earlier year are marked "From year 1", and classes can come from different blocks and years without overlapping. _(Claude, Dec 22)_

### Enroll in all
- [x] **Enroll in all N subjects** → one message with the result for every subject; the list now shows Awaiting approval (or Enrolled). _(Claude, Dec 21)_
- [x] If a class filled up in the meantime → that subject is listed as not requested, with the reason; the rest go through. _(Claude, Dec 22)_
- [x] Only one approval email arrives for all the subjects together. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: the Registrar's "Approve all" sent one email per subject (4 for 4); it now sends one ("5 Slots Approved").
- [x] After approval, "See your schedule" opens My schedule with every class. _(Claude, Dec 22)_
  - Dec 22: with automatic approval, "Enroll in all 5 subjects" said "5 approved" with the link, and My schedule showed all five.

### STU-07 / STU-08 Browse and reserve one seat
- [x] **Reserve seat** on one recommended subject → only that one is requested. _(Claude, Dec 21)_
- [x] The section cards below show live seats left; "Show every section" shows the wider list, which cannot be requested. _(Claude, Dec 22)_
  - Fixed by Claude, Dec 22: "Show every section" offered Request seat on 33 cards outside the student's subjects, and on other sections of subjects they already held; those now say "Not one of your subjects" or "Your seat is in …".
- [x] Request a section that overlaps one you hold → refused, naming the class and time. _(Claude, Dec 21)_
- [x] Request a second section of a subject you already requested → refused. _(Claude, Dec 21)_
- [x] Request a subject over the unit ceiling (System parameters) → refused, naming the ceiling. _(Claude, Dec 21)_
- [x] Request a subject whose prerequisite is not passed → refused, naming it. _(Claude, Dec 21)_
- [x] A co-requisite pair: request the dependent first → refused, "request a seat in X first"; request X, then the dependent → allowed. _(Claude, Dec 21)_
- [x] Double-click Request seat → only one request is created. _(Claude, Dec 21)_
- [x] Turn the enlistment switch off → requests are refused, naming the switch. _(Claude, Dec 21)_
- [ ] A class during the student's OJT duty → the student is asked first, and can request it anyway.

### Automatic seat approval (FR-ENL-21)
- [x] With **Approve seat requests automatically** off → every request waits for the Registrar. _(Claude, Dec 21)_
- [x] Turn it on → a request that passes every check is approved at once; the page says so. _(Claude, Dec 21)_
- [x] Requests made before the switch still wait for the Registrar. _(Claude, Dec 21)_
- [ ] A full class, a class during OJT duty, and a student with no academic record and a missing prerequisite still go to the Registrar.
  - Partly checked by Claude, Dec 21: a full class is refused to the student ("pick another section"); the rest was not tried.

### STU-09 / STU-10 Cancel and drop
- [x] Cancel a pending request → Cancelled. _(Claude, Dec 21)_
- [x] Drop an approved class → it asks first; the seat goes back; the class leaves My schedule. _(Claude, Dec 22)_
- [x] Drop a co-requisite while keeping the subject that needs it → refused, naming that subject. _(Claude, Dec 21)_
- [x] After enlistment closes, Drop is refused and points to the Registrar. _(Claude, Dec 21)_

### STU-11 / STU-12 / STU-13 Enrolled, COR, schedule, notices
- [x] With every possible subject approved → the student shows Enrolled; download the COR. _(Claude, Dec 21)_
- [x] My schedule shows the week with room, teacher and amended marks. _(Claude, Dec 21)_
- [ ] The student received emails and bell notices for: login details, SIS confirmed, reminders, evaluation completed, seat approved / rejected / released, schedule published, class moved.
  - Partly checked by Claude, Dec 23: emails are queued for the login details, SIS confirmed, document reminders, seat approved, seat rejected, schedule published and class moved, each checked by a server test. Evaluation completed and seat released are bell notices only (no email), also checked by tests. Whether they reach a real inbox needs mail turned on.

---

## 8. Faculty Member

- [x] FAC-01: My schedule shows the week with block, room, time and seats taken; "Preview · not yet published" before publishing. _(Claude, Dec 22)_
  - Dec 22: the hover box shows the seats ("0 / 40"); with the classes not published the page says "Preview · not yet published".
- [x] FAC-02: notified when the load changes, the schedule is published, and a class is moved. _(Claude, Dec 22)_
  - Dec 22: a teacher's notices include "Your teaching load was updated", "Your teaching schedule is published" and "Schedule change: GE201".
- [x] FAC-03: the dashboard shows this week's classes. _(Claude, Dec 22)_

---

## 9. School Admin

- [x] SA-01 School years: create, edit, set active; delete one in use → refused. _(Claude, Dec 22)_
  - Dec 22: setting another year active makes it the only active one (then set back).
- [x] SA-02 Semesters: at most one First and one Second per year; delete one in use → refused. _(Claude, Dec 21)_
- [x] SA-03 Buildings and rooms: add with capacity and kind; delete one in use → refused. _(Claude, Dec 22)_
  - Dec 21: deleting a room in use is refused. Dec 22: a room added on the page keeps its capacity and type.
- [x] SA-04 / SA-05: System parameters and User management are **not** in the School Admin's sidebar, and the server refuses them. Both are the Super Admin's (part 10). _(Claude, Dec 21)_
- [x] SA-06 Audit trail: filter by action, user and date; entries for sign-ins, checklists, seats, schedules, overrides, publishing and users are there; nothing can be edited or deleted. _(Claude, Dec 22)_
  - Dec 22: entries of every listed kind can be filtered; there is nothing to edit or delete, and the server refuses both (405).
- [x] SA-07 Email outbox: queued, sent and failed mail listed; Retry resends a failed one. _(Claude, Dec 22)_
  - Dec 22: the All / Queued / Sent / Failed filters, the failed banner, and Retry.
- [x] SA-08 Roll over: create and activate the next semester → the old one is deactivated; every queue follows the new term; settings unchanged. _(Claude, Dec 21)_
- [x] SA-09 Archive an old term → its schedule is read-only; archiving the active term → refused. Export the semester and settings bundles. _(Claude, Dec 22)_
  - Dec 21: archiving. Dec 22: both bundles download as Excel workbooks.
- [x] Role access: clear a page for a role → that role loses the page and the server refuses it; tick it again → back. _(Claude, Dec 21)_
- [x] Bug reports & feedback: a report sent with **Report a problem** appears here. _(Claude, Dec 21)_

## 10. Super Admin

- [x] SUP-01 Survey recipients: pick users by role, send → each gets a single-use link. _(Claude, Dec 22)_
  - Dec 22: 16 students chosen by role got 16 invitations, none to staff; each link works once.
- [x] SUP-02 Rating survey: response rate, mean per ISO 25010 characteristic with its meaning, and comments. _(Claude, Dec 22)_
  - Dec 22: response rate 6.2%, a mean and meaning (4, Agree) for each of the 8 characteristics, and the comment.
- [x] SUP-03 Only the Super Admin can create or assign a School Admin. _(Claude, Dec 21)_

### User accounts (FR-AUTH-07, use cases AH-13 / SA-05)
- [x] Create, edit, reset the password, deactivate and reactivate an account of each role. _(Claude, Dec 22)_
  - Dec 22: an account of each of 8 roles.
- [x] A deactivated account cannot sign in. _(Claude, Dec 21)_
- [x] You cannot deactivate yourself or the last School Admin. _(Claude, Dec 21)_
- [x] An account with an email already in use → refused. _(Claude, Dec 21)_
- [x] An account you create is not forced to change its password; a student account from the SIS is. _(Claude, Dec 21)_

### System parameters (FR-PARAM, use case SA-04)
- [ ] Change the seat cap, enlistment switch, unit ceiling, minimum enrollment, engine limits, weights, day start, lab factor and school name → saved and audited.
  - Partly checked by Claude, Dec 22: the seat cap, lab factor and school name kept after a reload and are audited; the others were checked on Dec 21.
- [x] Lowering a value below existing records → the conflicts are listed, nothing is changed silently. _(Claude, Dec 22)_
  - Dec 22: a cap of 3 lists "39 sections in current terms sit above this cap. They keep their seats".
- [x] The three automatic switches (approve seats, clear students for enlistment, let the Registrar close a term) are **off** on a new installation. _(Claude, Dec 21)_

---

## 11. OJT Monitoring

Full steps and expected results are in `../SENGEN-OJT-and-Clearance-Test-Cases.md`. Tick each ID here.

- [ ] SH-01 – SH-07 Shared checks
- [ ] OJT-01 – OJT-03 Hours per program and the daily limit
- [ ] OJT-05 OJT subject lists its students
- [ ] OJT-06 – OJT-07 Resume
- [ ] OJT-09 – OJT-15 Agency details, MOA and ready to start
- [ ] OJT-16 – OJT-20 Time in and out, missed times, refused times
- [ ] OJT-23 – OJT-26 Daily journal, photos, sending and review
- [ ] OJT-28 – OJT-29 Hours for the Academic Head and the student
- [ ] OJT-32 – OJT-33 Completion and the report
- [ ] OJT-35 – OJT-40 Termination and changing agencies
- [ ] ADD-03 Agency terms before the signed MOA
- [ ] ADD-04 – ADD-06 File backups
- [ ] ADD-07 Unfinished OJT continues next term
- [ ] ADD-10 – ADD-11 OJT coordinators

## 12. Student Clearance

- [ ] CLR-01 – CLR-03 Clearance period, offices and types
- [ ] CLR-04 – CLR-05 Deficiencies and proof
- [ ] CLR-07 – CLR-08 Signing one and several
- [ ] CLR-10 Student sees each office's status
- [ ] CLR-12 – CLR-15 Final approval, certificate, QR check, revoking
- [ ] CLR-16 Promissory note
- [ ] CLR-18 – CLR-19 Academic Head approval of requests
- [ ] CLR-20 – CLR-28 Signing order, queue numbers, holds
- [ ] CLR-31 – CLR-32 Fully Cleared
- [ ] INT-01 – INT-07 Links to enrollment
- [ ] ADD-01 – ADD-02 An unfinished clearance blocks the next term, unless allowed
- [x] ADD-08 – ADD-09 Role access _(Claude, Dec 21)_

---

## 13. Android app (students)

- [ ] SEN-GEN app page: download and install the APK on an Android phone.
- [ ] Sign in as a student → the same pages as the website; a staff account is refused.
- [ ] When a newer release is published, the app offers the update.

## 14. Not built yet (do not test)

STU-P1 swap section, STU-P2 waitlist, STU-P3 petition, STU-P4 withdraw from the term, REG-10 assisted enlistment
and late adds, AH-P1 dissolve a section, AH-P2 forecast demand.

---

## Problems found

| # | Checklist item | What happened | Steps to repeat | Account | Severity (High / Medium / Low) | Fixed in version |
|---|---|---|---|---|---|---|
| 1 | ALL-08 Sign out | After signing out, Back showed the student's dashboard (name, student number, papers) | Sign in as a student, open two pages, sign out, press Back | Student A | High | Fixed by Claude on Dec 21, not yet in a version |
| 2 | REG-01 Correct the program | Nobody can change a student's program or student type after the SIS is sent | Open a registration as the Registrar: Program is read-only | Registrar | Medium | Fixed by Claude on Dec 22, not yet in a version |
| 3 | REG-13 Academic records | The Academic Head can save a student's academic record; FR-ENL-15 says the Registrar maintains it | Sign in as the Academic Head, open Academic records, change a result, save | Academic Head | Low | Fixed by Claude on Dec 22, not yet in a version |
| 4 | REG-04 Evaluation | A completed evaluation could still be changed by a request sent straight to the server, even setting subjects back to undecided, without reopening it | Send a save for a completed sheet | Registrar | Medium | Fixed by Claude on Dec 21, not yet in a version |
| 5 | AH-09 / STU-13 | My schedule did not mark a class moved after publishing; only the COR did | Move a published class, open My schedule as a student with a seat | Student A | Low | Fixed by Claude on Dec 21, not yet in a version |
| 6 | AH-06 / STU-13 | A class after 6 pm was not shown on the board or on My schedule; time slots run until 9 pm | Place or move a class to 18:00–21:00 | Academic Head, student | Medium | Fixed by Claude on Dec 21, not yet in a version |
| 7 | ADM-01 | A second requirement with the same name as one in use was accepted; the checklist would show it twice and the import could not tell the columns apart | Add a requirement with the name of an existing one | Admission Officer | Low | Fixed by Claude on Dec 21, not yet in a version |
| 8 | Enroll in all / REG-06 | The Registrar's "Approve all" for one student sent one approval email per subject (4 emails for 4 subjects) | Student enrolls in all, Registrar approves their whole load, look at the outbox | Registrar, Student A | Low | Fixed by Claude on Dec 22, not yet in a version |
| 9 | STU-07 | "Show every section" offered Request seat on sections the student cannot take (outside their subjects, or a second section of a subject they hold); the server then refused | Student: Subject enlistment → Show every section → Request seat on another program's class | Student A | Low | Fixed by Claude on Dec 22, not yet in a version |
| 10 | ALL-05 Your work today | "transferees to evaluate" opened Evaluate transferee with every evaluation, completed ones too (5 rows for a count of 2) | Registrar dashboard → transferees to evaluate | Registrar | Low | Fixed by Claude on Dec 22, not yet in a version |
| 11 | STU-06 My subjects | My subjects showed only two PDF buttons; the use case says it lists this term's subjects with back subjects and repeats | Student: open My subjects | Student C | Medium | Fixed by Claude on Dec 22, not yet in a version |
| 12 | ADM-04 Student number | An assigned official student number did not show on any of the student's pages | Assign a number, then open the student's Document requirements | Admission Officer, Student A | Low | Fixed by Claude on Dec 22, not yet in a version |
| 13 | ALL-01 / ALL-03 | When mail could not be sent, the page still said the sign-in code, the two-step code or the email-change link was emailed | Turn mail off, sign in with two-step on, or change email | Any | Medium | Fixed by Claude on Dec 22, not yet in a version |
| 14 | REG-01 Confirm | Confirming a registration sent the student no email | Confirm one registration | Registrar | Medium | Fixed by Claude on Dec 22, not yet in a version |
| 15 | ADM-06 Revoke | Revoke took a clearance away at once, without asking | Pre-authorization → Revoke | Admission Officer | Low | Fixed by Claude on Dec 22, not yet in a version |
| 16 | ADM-01 Reorder | Requirements could not be reordered | Requirements → change the order | Admission Officer | Low | Fixed by Claude on Dec 22, not yet in a version |
| 17 | REG-15 Shiftee evaluation | Saving a shiftee's evaluation sheet failed with a server error once the other subjects were decided | Shift a student, then decide the rest of their sheet and save | Registrar | High | Fixed by Claude on Dec 22, not yet in a version |
| 18 | GST-01 / GST-02 | After submitting an SIS or a term activation, the page said the email (with the sign-in details) or the receipt was on its way, even when it could not be sent | Turn mail off and submit an SIS or request a term activation | Guest | Medium | Fixed by Claude on Dec 22, not yet in a version |
| 19 | REG-05 Printing | Printing a page showed the sidebar, top bar and page buttons, and only the rows on screen; "By week" listed classes out of time order | Publishing → By week → Ctrl+P | Registrar | Low | Fixed by Claude on Dec 23, not yet in a version |
| 20 | AH-07 / REG-05 | A timetable with a room or teacher booked twice could still be finalized and published. The local database has 13 such clashes among its published classes, left from July | Finalize or publish a timetable that has a clash | Academic Head, Registrar | High | Fixed by Claude on Dec 23, not yet in a version: finalize and publish now refuse and name each clash. The 13 already published stay until moved on the board |
| 21 | ALL-06 Help & about | Help & about left out or misdescribed several steps and roles | Help & about | All | Low | Fixed by Claude on Dec 23, not yet in a version |

## Summary

| Part | Checked | Passed | Failed | Skipped |
|---|---|---|---|---|
| 1. Every signed-in user | | | | |
| 2. Guest | | | | |
| 3. Student, before enlistment | | | | |
| 4. Admission Officer | | | | |
| 5. Registrar | | | | |
| 6. Academic Head | | | | |
| 7. Student enlistment | | | | |
| 8. Faculty Member | | | | |
| 9. School Admin | | | | |
| 10. Super Admin | | | | |
| 11. OJT Monitoring | | | | |
| 12. Student Clearance | | | | |
| 13. Android app | | | | |
