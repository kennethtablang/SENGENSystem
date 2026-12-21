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

- [ ] A school year and its two semesters exist, and one semester is **active**.
- [ ] Buildings and rooms exist, including a computer lab.
- [ ] Each program has a curriculum with subjects for year 1 and year 2, and at least one prerequisite.
- [ ] Class sections (blocks) exist for the active term, for example ITP 1-A and ITP 1-B.
- [ ] Faculty members exist and have a load for the active term.
- [ ] The Email outbox page opens. Note whether real email is sent; if not, check the outbox instead of an inbox.

---

## 1. Every signed-in user

### ALL-01 Sign in
- [x] Sign in with a correct email and password → the dashboard for that role opens. _(Claude, Dec 21)_
- [x] Sign in with a wrong password → "invalid email or password", without saying which part is wrong. _(Claude, Dec 21)_
- [x] Sign in to a deactivated account → refused. _(Claude, Dec 21)_
- [x] Enter the wrong password 5 times on one account → the account is locked for 15 minutes, even with the right password; the message says so. _(Claude, Dec 21)_
- [ ] More than 20 sign-in attempts in a minute from one computer → you are told to wait.
  - Partly checked by Claude, Dec 21: the server refuses with "429 too many requests"; the wording on the page was not seen.
- [ ] With two-factor sign-in on: a code is emailed; a wrong code is refused; a new code can be asked for.
  - Partly checked by Claude, Dec 21: a wrong code is refused ("4 attempts left"), a new code can be asked for, and the right code signs in. (No mail server on the copy, so the email itself was not seen.)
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
- [ ] Ask for an email change → a link goes to the **new** address; the email changes only after it is opened.
  - Partly checked by Claude, Dec 21: the email changes only after the link is opened, and you then sign in with the new one. (No mail server on the copy, so the email itself was not seen.)
- [x] Ask for an email already used by another account → refused. _(Claude, Dec 21)_
- [x] Turn two-factor sign-in on and off. _(Claude, Dec 21)_
- [x] As a student: the **Student record** card shows the official number, program and year level, and cannot be edited. _(Claude, Dec 21)_
- [x] Sign in on a second browser, then change your password in the first → the second browser is signed out ("Your password was changed"). _(Claude, Dec 21)_

### ALL-04 Notifications
- [ ] The bell shows a number when something new arrives (wait up to a minute).
  - Partly checked by Claude, Dec 21: the count of unread notices is right; the bell refreshing on its own was not watched.
- [ ] Open a notice → its link opens the right page.
- [x] Mark one, then all, as read → the number goes to zero. _(Claude, Dec 21)_

### ALL-05 Dashboard and enrollment stage
- [ ] Each role sees its own dashboard: staff figures, a student's steps, a faculty member's week.
- [ ] The enrollment stage at the top is the same for every role.
- [ ] Staff: **Your work today** lists each queue that has work, with a count and a link.
  - Partly checked by Claude, Dec 21: the Registrar's counts match the lists they open (8 registrations, 1 transferee, 2 ready to clear); the panel itself was not seen.
- [ ] Open each link → the page opens already filtered, and the number of rows matches the count.
  - Partly checked by Claude, Dec 21: registrations, transferees and students ready to clear match their lists; the other queues and the filtered pages were not opened.
- [x] A role with nothing waiting sees no empty list. _(Claude, Dec 21)_

### ALL-06 Settings and help
- [ ] Switch light / dark theme → every card, table, dialog and form follows; nothing stays bright white in dark theme.
  - Partly checked by Claude, Dec 21: no bright cards on any page; dialogs and forms opened from a page were not checked.
- [ ] Change density, motion, 12/24-hour time and table stripes → each takes effect at once and stays after a reload.
  - Partly checked by Claude, Dec 21: Dark theme takes effect at once and stays after a reload; the other settings were not tried.
- [ ] Help & about: the steps, the roles and the questions match what the system does.
- [x] Help & about → What's new lists this version's changes. Students see no *Staff* section. _(Claude, Dec 21)_

### ALL-07 Evaluation survey
- [ ] Open the survey link from the email without signing in → the survey opens.
  - Partly checked by Claude, Dec 21: the link opens signed out, all 11 items must be answered, and the answers are thanked and counted. (No mail server on the copy, so the email itself was not seen.)
- [ ] Switch English / Filipino, rate every item, add a comment, submit → thanked.
  - Partly checked by Claude, Dec 21: rating every item and submitting is thanked; switching language was not tried.
- [x] Open the same link again → "already answered". _(Claude, Dec 21)_

### ALL-08 Sign out
- [x] Sign out → the sign-in page; the Back button does not show the old page's data. _(Claude, Dec 21)_

### Across every page (check as you go)
- [x] Type into a form, then click outside it or press Escape → it asks before throwing away what you typed. _(Claude, Dec 21)_
- [x] With a dialog open on top of a form, Escape closes only the dialog. _(Claude, Dec 21)_
- [x] Leave a long form (the SIS) with unsaved changes → the browser asks first. _(Claude, Dec 21)_
- [x] Tables can be sorted by clicking a heading, and show pages of rows. _(Claude, Dec 21)_
- [x] Rows that open a record can be reached with Tab and opened with Enter. _(Claude, Dec 21)_
- [ ] On a phone-sized screen (about 390 px wide), no page scrolls sideways and every button can be pressed.
  - Partly checked by Claude, Dec 21: no page scrolls sideways at 390 px; pressing every button was not checked.

---

## 2. Guest (no account)

### Landing page
- [x] Open the site signed out → the student landing page; Sign in leads to `/login`. _(Claude, Dec 21)_
- [ ] The sample schedule on the landing page flags an overlap when a class is moved onto another.

### GST-01 Submit the Student Information Sheet (stage: Registration or Document submission)
- [x] Every text field turns to capital letters as you type. _(Claude, Dec 21)_
- [x] The address picker: province → city → barangay, each list depends on the one before. _(Claude, Dec 21)_
- [x] Submit without opening, reading and accepting the terms → refused, with "You must read and accept the terms and conditions to register." (Submit is not disabled; it says why.) _(Claude, Dec 21)_
- [x] Submit with required fields empty, a bad email and a bad date → each field says what is wrong; nothing is saved. _(Claude, Dec 21)_
- [ ] Submit a complete form → a registration number is shown; an email has the login and a temporary password.
  - Partly checked by Claude, Dec 21: the number is given and a login is made that must change its password. (No mail server on the copy, so the email itself was not seen.)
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
- [ ] First sign-in with the emailed password → the change-password page; nothing else opens until it is done.
  - Partly checked by Claude, Dec 21: signing in with the temporary password opens nothing else until it is changed (the server refuses other pages).
- [x] Set a new password → the dashboard opens; the temporary password no longer works. _(Claude, Dec 21)_

### STU-02 Link the account to a student record
- [ ] On an account not linked yet: Document requirements → claim card → wrong date of birth → refused without saying which fact is wrong.
  - Partly checked by Claude, Dec 21: a wrong date of birth is refused without saying which fact is wrong. The account email must also match the SIS. An unknown student number is told the number was not found.
- [x] Right number and date of birth → linked. _(Claude, Dec 21)_
- [x] Try to link a record already linked to another account → refused. _(Claude, Dec 21)_

### STU-03 View and correct own SIS
- [ ] My SIS before confirmation: correct the mobile number and the address → saved.
- [x] Program, student type and email cannot be changed by the student. _(Claude, Dec 21)_
- [ ] After the Registrar confirms: the student can still correct the same fields (FR-SIS-13). Only a rejected SIS is locked.
  - Partly checked by Claude, Dec 21: a confirmed student's change was saved; a rejected SIS was not tried.

### STU-04 Track document requirements
- [x] The list shows only the papers for the student's program and type, each with its status. _(Claude, Dec 21)_
- [ ] Papers needed for clearing to enlist are marked.
- [x] ITP students are not asked for the health papers. _(Claude, Dec 21)_

### STU-05 Follow the enrollment journey
- [ ] The dashboard steps match where the student is, and the current step says what is still needed.
- [ ] A transferee has the extra step "Get your credits evaluated"; a new student does not.

### STU-06 My subjects
- [ ] My subjects shows the whole curriculum with what is passed, credited and still to take.
- [ ] Download the prospectus PDF → it opens and matches.
  - Partly checked by Claude, Dec 21: the PDF downloads; its contents were not compared.

---

## 4. Admission Officer

### ADM-01 Requirements catalog
- [x] Manage requirements: add a requirement for one program and new students only → only those checklists get it. _(Claude, Dec 21)_
- [ ] Rename, reorder, mark "required for pre-authorization", allow a certificate of grades.
- [x] Archive one → it leaves new checklists; old checklists keep their history. _(Claude, Dec 21)_
- [ ] Import a checklist from .xlsx or .csv → students are matched by Student ID first, then by name; unmatched rows are listed.
  - Partly checked by Claude, Dec 21: matched by registration number; an unknown name is listed and left out; a paper is not lowered unless "allow lowering" is chosen; only the chosen rows are saved. Matching by Student ID or by name alone was not tried.
- [x] Export the checklists → the file opens in Excel. _(Claude, Dec 21)_

### ADM-02 Record document submissions
- [x] Open a student and set papers to original / photocopy / certificate of grades → saved, and the student sees it. _(Claude, Dec 21)_
- [x] Choose a status the requirement does not accept → refused. _(Claude, Dec 21)_
- [ ] **Mark all received** on a student with missing papers → one confirmation, then every missing paper is recorded at once.
  - Partly checked by Claude, Dec 21: every missing paper is recorded in one action; the confirmation on the page was not seen.
- [ ] Papers that do not apply to the student are not changed by Mark all received.
- [ ] The dashboard completion rate goes up.

### ADM-03 Document reminders
- [ ] Remind one student → an email naming only the papers that student is missing.
- [x] Remind every incomplete student → one email each, in the outbox. _(Claude, Dec 21)_

### ADM-04 Official student number
- [ ] Assign a number to one student → shown on their record card.
- [x] Assign a number already used by another student → refused. _(Claude, Dec 21)_
- [x] **Import from Excel**: preview first → nothing changes until you confirm. _(Claude, Dec 21)_
- [x] Confirm the import → new numbers saved; a student who already has a different number is left as is and listed. _(Claude, Dec 21)_
- [x] Rows that cannot be matched, or match two students, are listed with the reason. _(Claude, Dec 21)_

### ADM-05 Validate a term activation
- [x] Open Term activations → student C's request with the year level they will enter. _(Claude, Dec 21)_
- [ ] Approve it → the student is active for the term and gets an email; the year level is updated.
  - Partly checked by Claude, Dec 21: approved, with the year level updated. (No mail server on the copy, so the email itself was not seen.)
- [x] Approve another with a changed year level → saved, and the change is in the audit trail. _(Claude, Dec 21)_
- [ ] Reject one with a reason → the student is told.
  - Partly checked by Claude, Dec 21: rejected with the reason kept. (No mail server on the copy, so the email itself was not seen.)
- [x] Reject a term activation, then press Cancel in the reason box → not rejected. _(Claude, Dec 21)_
- [x] **Select several → Approve**: the ones whose declared year level differs are left for you, one by one, with the reason. _(Claude, Dec 21)_

### ADM-06 Pre-authorize (also the Registrar)
- [x] Pre-authorization lists each student as Ready or Blocked, with what blocks them. _(Claude, Dec 21)_
- [x] Clear a Ready student → their Subject enlistment opens. _(Claude, Dec 21)_
- [x] Try a Blocked one → refused, naming the missing paper or the unconfirmed SIS. _(Claude, Dec 21)_
- [x] **Select all on this page → clear** → only Ready students are cleared; the rest are named with the reason. _(Claude, Dec 21)_
- [ ] Revoke a clearance → the student cannot enlist again; the audit trail has it.
  - Partly checked by Claude, Dec 21: the student cannot enlist after the revoke; the audit entry was not looked for.
- [x] With **Clear students for enlistment automatically** on (System parameters): a student is cleared as soon as the SIS is confirmed and the required papers are recorded. _(Claude, Dec 21)_
- [x] A student whose clearance was revoked is **not** cleared again automatically. _(Claude, Dec 21)_
- [x] With the switch off: nobody is cleared without a person. _(Claude, Dec 21)_

### ADM-07 / ADM-08
- [ ] Transferee evaluation: see REG-04.
- [ ] Curriculum prospectus: download one program and year → a PDF with the right subjects.

---

## 5. Registrar

### REG-01 Confirm SIS registrations
- [ ] Registration (SIS) shows this term's queue; a search finds older terms too.
  - Partly checked by Claude, Dec 21: the search finds a record; older terms were not tried.
- [ ] Open a registration, correct the program, student type and email → saved; the checklist follows the new program.
  - FAIL (Claude, Dec 21): the program and student type cannot be changed by anyone after the SIS is sent. The page shows them read-only and the server ignores them. The email can be changed.
- [ ] Confirm → the student gets an email.
  - Partly checked by Claude, Dec 21: confirming works; no mail server, so the email was not seen.
- [x] Reject student D's duplicate (one click, no reason is asked) → hidden from the queue; "View rejected" shows it, and Restore sends it back for review. _(Claude, Dec 21)_
- [x] **Select several → Confirm**: records with the same name and birth date as another are skipped and named. _(Claude, Dec 21)_

### REG-02 Pre-enrollment import
- [x] Download the template, fill in 5 rows with 1 bad row and 1 duplicate, upload → a row-by-row report; good rows are loaded. _(Claude, Dec 21)_
- [ ] Upload the same file again → nothing new is created.
  - Partly checked by Claude, Dec 21: the same results file again adds nothing; the rows are reported as Updated rather than unchanged.

### REG-04 Evaluate a transferee (student B)
- [x] Open the transferee → the curriculum in terms, every subject undecided. _(Claude, Dec 21)_
- [ ] Mark some Credited (with the old school's subject and grade) and some To take; **Credit all** and **All to take** work on a block.
  - Partly checked by Claude, Dec 21: credited with the old subject and grade, and To take, are saved; the Credit all and All to take buttons were not tried.
- [x] Save → "In progress"; leave and come back → decisions kept. _(Claude, Dec 21)_
- [x] Complete with a subject undecided → refused, naming it. _(Claude, Dec 21)_
- [x] Complete → a year level is suggested from the credited units; change it → saved. _(Claude, Dec 21)_
- [ ] The student is notified and can now enlist. Download the evaluation PDF.
  - Partly checked by Claude, Dec 21: the student gets a bell notice and can enlist again. SEN-GEN has no evaluation PDF to download; this line asks for something that does not exist.
- [x] Reopen → the student cannot enlist until it is completed again. _(Claude, Dec 21)_

### REG-05 Publish the schedule
- [x] Before the Academic Head finalizes: publishing is refused. _(Claude, Dec 21)_
- [x] After: the preview shows the classes, faculty and students to be told; confirm → published, emails in the outbox. _(Claude, Dec 21)_
- [ ] View the schedule by class, by week and by day, and print each.

### REG-06 Decide seat requests
- [ ] Enlistment approvals shows this term's requests; filter and sort by student, subject and seats left.
- [ ] Approve one → the student's schedule shows the class; the seat count goes up by one.
  - Partly checked by Claude, Dec 21: approved; a section's count is right after approval (2 of 2).
- [ ] Reject one with a reason, and one without (the reason is optional) → the student is told by email and bell, with the reason when one was given.
  - Partly checked by Claude, Dec 21: a rejection with no reason is accepted; the student's email and bell were not checked.
- [x] Reject a seat request, then press Back in the reason box → not rejected. _(Claude, Dec 21)_
- [ ] Approve a student's whole load, a selection, and the whole queue → each request is checked; full sections and overlaps are skipped with the reason.
  - Partly checked by Claude, Dec 21: a selection across two students: the one that no longer fit was skipped as full, the rest approved; the whole queue was not tried.
- [x] Two staff approve the last seat at the same time → only one gets it. _(Claude, Dec 21)_

### REG-07 Raise a section's seat cap
- [x] Raise a full section's cap with a reason → the waiting request can be approved. _(Claude, Dec 21)_
- [x] Below the seats already taken → refused. _(Claude, Dec 21)_
- [ ] Above 40, or above the smallest room it meets in → refused for the Academic Head; the Registrar can go past with a reason and it is marked *Override*.
  - Partly checked by Claude, Dec 21: the Academic Head is refused past 40, and the Registrar is saved with a reason; the room limit and the *Override* mark were not checked.

### REG-08 Release a seat
- [x] Drop a student's approved seat with a reason → seat returned; the student is told. _(Claude, Dec 21)_

### REG-09 Seat counts
- [x] When a section's count does not match its approved seats, it is listed; correct it → the numbers match. _(Claude, Dec 21)_

### REG-11 Enrollment status and COR
- [x] Each student shows Enrolled, Partly enlisted or Not enlisted. _(Claude, Dec 21)_
- [ ] Download a student's COR → their subjects, sections, schedule and status for this term.
  - Partly checked by Claude, Dec 21: the PDF downloads for the Registrar and the student, and another student is refused; its contents were not read.

### REG-12 Reports
- [x] Open each report for the active term: registrations, enlistment, document completion, room use, faculty load. _(Claude, Dec 21)_
- [x] Export each to .xlsx, and the whole semester bundle → the files open. _(Claude, Dec 21)_
- [ ] A report open on one computer updates when a seat is approved on another.

### REG-13 Academic records
- [x] Open student C's sheet → their curriculum; mark subjects Passed / Failed / Dropped and save. _(Claude, Dec 21)_
- [ ] The Academic Head can open a sheet but not save it (FR-ENL-15: the Registrar maintains the records).
  - FAIL (Claude, Dec 21): the Academic Head can save a sheet. Waiting for your decision whether that is wanted.
- [x] Import results from .xlsx → added and updated rows are reported; a bad row does not stop the good ones. _(Claude, Dec 21)_
- [ ] Import a row for a subject code used by several programs (NSTP, GEDC) → it goes to the student's own subject.
- [ ] Import the same file again with one verdict changed → that row is updated, not duplicated.
  - Partly checked by Claude, Dec 21: importing again updates the same rows instead of adding new ones; a changed verdict was not tried.

### Close the term (FR-ENL-23)
- [ ] With **Let the Registrar close a term** off → the card is not shown, and the server refuses.
  - Partly checked by Claude, Dec 21: the server refuses; the card was not looked at.
- [x] Turn it on, open the card while the term is still enlisting → refused: "Move the term to Enrollment closed first." _(Claude, Dec 21)_
- [x] Set the stage to Enrollment closed → the preview counts what will be recorded as Passed, what is already on file, and OJT left out. _(Claude, Dec 21)_
- [x] Record → every approved subject with no result is Passed. Results already on file are unchanged. _(Claude, Dec 21)_
- [ ] Change one to Failed by hand and one to Dropped by Excel import → both stay.
  - Partly checked by Claude, Dec 21: a Failed result recorded by hand stayed Failed; Dropped by Excel import was not tried.
- [x] Open the card again → "Nothing left to record". _(Claude, Dec 21)_

### REG-14 Term-activation window
- [x] Close the window → GST-02 refuses; pending requests can still be approved. _(Claude, Dec 21)_
- [x] Open it → GST-02 works again. Both are in the audit trail. _(Claude, Dec 21)_

---

## 6. Academic Head

### AH-01 Curricula and subjects
- [x] Create a curriculum with its effective school years; a second one of the same program for the same year → refused. _(Claude, Dec 21)_
- [ ] Add subjects with units, year, term, delivery (lecture / lab / both), hours, lab room kind and prerequisites.
- [x] A duplicate code in the same curriculum → refused. _(Claude, Dec 21)_
- [x] Delete a subject used by a section → refused. _(Claude, Dec 21)_

### AH-02 Class sections
- [ ] Create ITP 1-A and 1-B for the active term → they appear in Faculty load and on the board.
  - Partly checked by Claude, Dec 21: a block is created, a second with the same name is refused, and an unused one can be deleted. It was made without choosing a curriculum, and no subjects for it showed in Faculty load; why was not looked into. Try it on the page, choosing the curriculum.

### AH-03 Faculty load
- [ ] Assign load: tick subject × block pairs; the footer shows units against the ceiling.
  - Partly checked by Claude, Dec 21: the server refuses a load over the ceiling and a pair held by another teacher; the footer on the page was not seen.
- [ ] Go over the ceiling → Save is disabled.
- [ ] A pair held by another teacher shows who holds it.
- [ ] **Copy last year's load** → a preview of what will be added, what is already assigned and what cannot be copied (with the reason); Copy → added, and no class has two teachers.
  - Partly checked by Claude, Dec 21: the preview answers (nothing to copy on the test data); copying was not tried.

### AH-04 Time preferences
- [ ] Set a teacher's preferred times → the generated schedule follows them where it can.
  - Partly checked by Claude, Dec 21: preferred times are saved, and a window that ends before it starts is refused; whether the schedule follows them was not checked.

### AH-05 Generate the schedule
- [x] Generate → a schedule with no room, teacher or block overlap; labs in labs; the score and arrangement number shown. _(Claude, Dec 21)_
- [x] Generate again with the same arrangement number → the same schedule. _(Claude, Dec 21)_
- [x] Generate when a schedule is already published → it asks first and says what will be replaced. _(Claude, Dec 21)_
- [ ] A co-requisite not offered to a block → refused with the reason.

### AH-06 Adjust the schedule by hand
- [ ] On the board, drag a subject from the pool, move and resize a class, pick a room.
  - Partly checked by Claude, Dec 21: moving a class onto a room already in use, or to a Sunday, is refused with the reason; dragging on the page was not tried.
- [ ] Move a class onto a room or teacher already in use → refused with the reason.
- [ ] The hours tracker shows plotted against required hours.

### AH-07 Finalize or reopen
- [x] Finalize → the board and generator are locked; Reopen → editable again. _(Claude, Dec 21)_

### AH-08 Enrollment stage
- [x] Advance the stage one step at a time → every role sees the change; the SIS and enlistment open and close with it. _(Claude, Dec 21)_
- [x] Set an earlier stage to correct a mistake → allowed and audited. _(Claude, Dec 21)_

### AH-09 Amend a published class
- [ ] Move a published class → a warning first; then the teacher and every student with a seat are told "moved from … to …".
  - Partly checked by Claude, Dec 21: the moved class is marked amended, and the students' bell says "moved from … to …"; 5 emails were queued. The warning on the page was not seen.
- [x] The class is marked amended on My schedule and on the COR. _(Claude, Dec 21)_

### AH-10 Load and transparency
- [ ] Dashboard load bars show Balanced / Above / Below average / Overloaded / Unassigned correctly.
- [ ] The transparency panel says which rules and preferences placed a class.

### AH-12 Faculty loading and room reports
- [x] Search a teacher; download the Confirmation of Faculty Loading, the consolidated loading, block grids, room use and the bulk ZIP. _(Claude, Dec 21)_

### AH-13 User accounts (Super Admin only, FR-AUTH-07)
- [x] The Academic Head does not see User management, and the server refuses them. Test the accounts themselves in part 10. _(Claude, Dec 21)_

---

## 7. Student enlistment

Set the stage to **Subject enlistment** and turn the enlistment switch on. Student A is cleared; student B is
evaluated; student C has a failed subject on record.

### Recommended subjects (FR-ENL-24)
- [ ] Student A opens Subject enlistment → "Your recommended subjects" with their program, year and term.
- [ ] Each subject says why it is there, for example "1st year, First Semester of your curriculum".
- [ ] Each subject has one class with its day, time and room, and no two recommended classes overlap.
- [ ] "See your whole curriculum" opens My subjects.
- [ ] Choose another **Preferred block** → the classes change to that block where they fit.
- [ ] A subject with no published class says "No class yet"; a full one says "Full"; an overlapping one names the subject it clashes with.
- [ ] Student C: the failed subject is listed as "Take again"; a subject that needs it says "Pass … first" and has no button.
- [ ] A subject from an earlier term with no result on record is named under "No result on your record".
- [ ] Before the student is cleared: the list shows, but the buttons are disabled and the reasons are listed above.

### Regular or irregular (FR-ENL-25)
- [ ] Student A is labeled **Regular student**.
- [ ] Student B (transferee) is labeled **Irregular student** with the credited subjects and units.
- [x] Student B before the evaluation is completed → no list, only "Your list appears here once the Registrar finishes the evaluation." _(Claude, Dec 21)_
- [ ] Student B after → subjects not credited from an earlier year are marked "From year 1", and classes can come from different blocks and years without overlapping.
  - Partly checked by Claude, Dec 21: the transferee is labeled irregular, with the credited subjects counted; the "From year 1" marks were not looked at.

### Enroll in all
- [x] **Enroll in all N subjects** → one message with the result for every subject; the list now shows Awaiting approval (or Enrolled). _(Claude, Dec 21)_
- [ ] If a class filled up in the meantime → that subject is listed as not requested, with the reason; the rest go through.
- [ ] Only one approval email arrives for all the subjects together.
- [ ] After approval, "See your schedule" opens My schedule with every class.

### STU-07 / STU-08 Browse and reserve one seat
- [x] **Reserve seat** on one recommended subject → only that one is requested. _(Claude, Dec 21)_
- [ ] The section cards below show live seats left; "Show every section" shows the wider list, which cannot be requested.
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
- [ ] Drop an approved class → it asks first; the seat goes back; the class leaves My schedule.
- [x] Drop a co-requisite while keeping the subject that needs it → refused, naming that subject. _(Claude, Dec 21)_
- [x] After enlistment closes, Drop is refused and points to the Registrar. _(Claude, Dec 21)_

### STU-11 / STU-12 / STU-13 Enrolled, COR, schedule, notices
- [x] With every possible subject approved → the student shows Enrolled; download the COR. _(Claude, Dec 21)_
- [x] My schedule shows the week with room, teacher and amended marks. _(Claude, Dec 21)_
- [ ] The student received emails and bell notices for: login details, SIS confirmed, reminders, evaluation completed, seat approved / rejected / released, schedule published, class moved.
  - Partly checked by Claude, Dec 21: bell notices for seat approved and seat released arrived; the others and the emails were not checked.

---

## 8. Faculty Member

- [ ] FAC-01: My schedule shows the week with block, room, time and seats taken; "Preview · not yet published" before publishing.
  - Partly checked by Claude, Dec 21: the faculty member's week shows their classes with block, room, time and seats; the preview mark before publishing was not seen.
- [ ] FAC-02: notified when the load changes, the schedule is published, and a class is moved.
- [ ] FAC-03: the dashboard shows this week's classes.

---

## 9. School Admin

- [ ] SA-01 School years: create, edit, set active; delete one in use → refused.
  - Partly checked by Claude, Dec 21: deleting the year in use is refused; create, edit and set active were not tried.
- [x] SA-02 Semesters: at most one First and one Second per year; delete one in use → refused. _(Claude, Dec 21)_
- [ ] SA-03 Buildings and rooms: add with capacity and kind; delete one in use → refused.
  - Partly checked by Claude, Dec 21: deleting a room in use and a building with rooms are refused; adding was not tried.
- [x] SA-04 / SA-05: System parameters and User management are **not** in the School Admin's sidebar, and the server refuses them. Both are the Super Admin's (part 10). _(Claude, Dec 21)_
- [ ] SA-06 Audit trail: filter by action, user and date; entries for sign-ins, checklists, seats, schedules, overrides, publishing and users are there; nothing can be edited or deleted.
  - Partly checked by Claude, Dec 21: an entry cannot be deleted (there is no way to), and filtering by action works; the rest was not tried.
- [ ] SA-07 Email outbox: queued, sent and failed mail listed; Retry resends a failed one.
  - Partly checked by Claude, Dec 21: failed mail is listed with the reason, and Retry puts it back in the queue; sent mail was not seen (no mail server).
- [x] SA-08 Roll over: create and activate the next semester → the old one is deactivated; every queue follows the new term; settings unchanged. _(Claude, Dec 21)_
- [ ] SA-09 Archive an old term → its schedule is read-only; archiving the active term → refused. Export the semester and settings bundles.
  - Partly checked by Claude, Dec 21: an old term can be archived and its schedule is then read-only; archiving the active term is refused. The two bundles were not exported this round.
- [x] Role access: clear a page for a role → that role loses the page and the server refuses it; tick it again → back. _(Claude, Dec 21)_
- [x] Bug reports & feedback: a report sent with **Report a problem** appears here. _(Claude, Dec 21)_

## 10. Super Admin

- [ ] SUP-01 Survey recipients: pick users by role, send → each gets a single-use link.
  - Partly checked by Claude, Dec 21: one person invited by name gets a link that works once; inviting by role was not tried.
- [ ] SUP-02 Rating survey: response rate, mean per ISO 25010 characteristic with its meaning, and comments.
  - Partly checked by Claude, Dec 21: one answer is counted in the response rate; the means and their meaning were not read.
- [x] SUP-03 Only the Super Admin can create or assign a School Admin. _(Claude, Dec 21)_

### User accounts (FR-AUTH-07, use cases AH-13 / SA-05)
- [ ] Create, edit, reset the password, deactivate and reactivate an account of each role.
  - Partly checked by Claude, Dec 21: a Registrar account: created, renamed and moved to Admission Officer, password reset, deactivated (an open session stops too) and reactivated. The other roles were not tried.
- [x] A deactivated account cannot sign in. _(Claude, Dec 21)_
- [x] You cannot deactivate yourself or the last School Admin. _(Claude, Dec 21)_
- [x] An account with an email already in use → refused. _(Claude, Dec 21)_
- [x] An account you create is not forced to change its password; a student account from the SIS is. _(Claude, Dec 21)_

### System parameters (FR-PARAM, use case SA-04)
- [ ] Change the seat cap, enlistment switch, unit ceiling, minimum enrollment, engine limits, weights, day start, lab factor and school name → saved and audited.
  - Partly checked by Claude, Dec 21: the unit ceiling and the seat cap are saved and audited; the other values were not tried.
- [ ] Lowering a value below existing records → the conflicts are listed, nothing is changed silently.
  - Partly checked by Claude, Dec 21: lowering the seat cap to 1 is saved and says 24 sections are above it, and no section is changed. It is reported as a count, not a list.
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
| 2 | REG-01 Correct the program | Nobody can change a student's program or student type after the SIS is sent | Open a registration as the Registrar: Program is read-only | Registrar | Medium | Waiting for your decision |
| 3 | REG-13 Academic records | The Academic Head can save a student's academic record; FR-ENL-15 says the Registrar maintains it | Sign in as the Academic Head, open Academic records, change a result, save | Academic Head | Low | Waiting for your decision |
| 4 | REG-04 Evaluation | A completed evaluation could still be changed by a request sent straight to the server, even setting subjects back to undecided, without reopening it | Send a save for a completed sheet | Registrar | Medium | Fixed by Claude on Dec 21, not yet in a version |
| 5 | AH-09 / STU-13 | My schedule did not mark a class moved after publishing; only the COR did | Move a published class, open My schedule as a student with a seat | Student A | Low | Fixed by Claude on Dec 21, not yet in a version |
| 6 | AH-06 / STU-13 | A class after 6 pm was not shown on the board or on My schedule; time slots run until 9 pm | Place or move a class to 18:00–21:00 | Academic Head, student | Medium | Fixed by Claude on Dec 21, not yet in a version |
| 7 | ADM-01 | A second requirement with the same name as one in use was accepted; the checklist would show it twice and the import could not tell the columns apart | Add a requirement with the name of an existing one | Admission Officer | Low | Fixed by Claude on Dec 21, not yet in a version |
| 8 | | | | | | |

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
