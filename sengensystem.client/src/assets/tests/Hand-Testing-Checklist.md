# SEN-GEN – What is left to check by hand

The open items of `SEN-GEN-Testing-Checklist.md` after Claude's checks on Dec 21 and 22, 2026 (details in
`Automated-Test-Results-2026-12-21.md`). Where part of an item was already proven, the line says only what is left.
Most of what is left is on the page itself, or in real emails, which the checks could not see.

When an item passes, tick it here and in `SEN-GEN-Testing-Checklist.md`. Write anything that fails in the
**Problems found** table at the end of that checklist.

## Try the fixes of Dec 22 first
These were changed after the checks, following the use case descriptions. Server tests pass; check them on the page.
- [x] **REG-01:** as the Registrar, Edit details on a registration → change the Program and the Student type → saved; the checklist shows the papers of the new program or type, and the student's subjects follow the new program _(Claude, Dec 22)_
- [ ] **REG-01:** a student with a class requested or enlisted → the program change is refused, with the reason
- [x] **REG-01:** the Admission Officer does not see Program and Student type in Edit details _(Claude, Dec 22)_
- [x] **REG-13:** as the Academic Head, Academic records → each sheet opens read-only (View); no import or close-term card _(Claude, Dec 22)_
- [x] **SA-04:** lower the seat cap below some sections → the card lists them (section, subject, term, seats, taken) _(Claude, Dec 22)_
- [ ] **REG-13:** import the same results file twice → the second time says "already on file", not "updated"
- [ ] **ADM-01:** Requirements → the ↑ and ↓ buttons move a requirement one place; the checklist and the import follow the new order
- [ ] **ADM-06:** Revoke on Pre-authorization asks first; Cancel keeps the clearance
- [ ] **REG-01:** Confirm a registration → the student gets "SIS Registration Confirmed"
- [ ] **REG-15:** after a shift, decide the rest of the shiftee's sheet and Save progress → saved (it failed before)
- [ ] **ALL-01:** with mail not working (for example a wrong mail password in the settings), sign in with two-step on → the page says the code could not be emailed, not that it was sent
- [ ] **GST-01:** submit an SIS on the page → the done page says the confirmation and the sign-in details are on their way (or, with mail not working, that they could not be sent and to ask the Admission Office)

## Before you start
- [ ] A school year with two semesters, one of them active
- [ ] Buildings and rooms, including a computer lab
- [ ] Each program has a curriculum for year 1 and year 2, with at least one prerequisite
- [ ] Class sections (blocks) for the active term, for example ITP 1-A and 1-B
- [ ] Faculty members with a load for the active term
- [ ] The Email outbox page opens; note whether real email is sent

## 1. Every user
- [x] Sign-in limit: the wording on the page after more than 20 attempts in a minute _(Claude, Dec 22)_
- [ ] Two-factor sign-in: the code arrives by email
- [ ] Forgot password: the reset email arrives, and its link works
- [ ] Email change: the link arrives at the **new** address
- [x] The bell count updates on its own (wait up to a minute) _(Claude, Dec 22)_
- [x] Open a notice → its link opens the right page _(Claude, Dec 22)_
- [x] Each role sees its own dashboard: staff figures, a student's steps, a faculty member's week _(Claude, Dec 22)_
- [x] The enrollment stage at the top is the same for every role _(Claude, Dec 22)_
- [x] Your work today: the panel shows each queue with a count and a link _(Claude, Dec 22)_
- [x] Each work-today link opens the page already filtered, with the same number of rows _(Claude, Dec 22)_
- [x] Dark theme: dialogs and forms opened from a page are dark too _(Claude, Dec 22)_
- [x] Density, motion, 12/24-hour time and table stripes take effect at once and stay after a reload _(Claude, Dec 22)_
- [ ] Help & about matches what the system does
- [ ] Survey: the email arrives and its link opens without signing in
- [x] Survey: switch English / Filipino _(Claude, Dec 22)_
- [x] On a phone (about 390 px), every button can be pressed _(Claude, Dec 22)_

## 2. Guest
- [x] The landing page's sample schedule flags an overlap when a class is moved onto another _(Claude, Dec 22)_
- [ ] SIS submitted → the email with the login and temporary password arrives

## 3. Student, before enlistment
- [x] First sign-in opens the change-password page _(Claude, Dec 22)_
- [x] The claim card on the page, with a wrong date of birth _(Claude, Dec 22)_
- [x] My SIS before confirmation: correct the mobile number and the address → saved _(Claude, Dec 22)_
- [x] A rejected SIS is locked _(Claude, Dec 22)_
- [x] Papers needed for clearing to enlist are marked _(Claude, Dec 22)_
- [x] The dashboard steps match where the student is, and the current step says what is still needed _(Claude, Dec 22)_
- [x] A transferee has the extra step "Get your credits evaluated"; a new student doesn't _(Claude, Dec 22)_
- [x] My subjects shows the whole curriculum: passed, credited and still to take _(Claude, Dec 22)_
- [x] The prospectus PDF matches the curriculum _(Claude, Dec 22)_

## 4. Admission Officer
- [x] Requirements: reorder on the page, and the two switches on the page _(Claude, Dec 22)_
- [ ] Checklist import: matching by Student ID, and by name only
- [x] Mark all received: the confirmation on the page _(Claude, Dec 22)_
- [x] Mark all received leaves papers that don't apply unchanged _(Claude, Dec 22)_
- [x] The dashboard completion rate goes up _(Claude, Dec 22)_
- [x] Remind one student → the email names only that student's missing papers _(Claude, Dec 22)_
- [x] Assign a student number to one student → it shows on their record card _(Claude, Dec 22)_
- [ ] Term activation approved or rejected → the student's email arrives, with the reason
- [x] Revoke a clearance → the audit trail has it _(Claude, Dec 22)_
- [ ] Transferee evaluation (see REG-04)
- [x] Curriculum prospectus for one program and year → a PDF with the right subjects _(Claude, Dec 22)_

## 5. Registrar
- [x] The SIS search finds older terms _(Claude, Dec 22)_
- [ ] Confirm a SIS → the student's email arrives
- [ ] Pre-enrollment import (REG-02): upload the same file again → nothing new is created
- [x] Evaluation: the **Credit all** and **All to take** buttons on a block _(Claude, Dec 22)_
- [x] Evaluation: download the evaluation PDF (on the completed sheet) and check the credited subjects, the remaining load and the year level _(Claude, Dec 22)_
- [ ] Print the schedule in each view (by class, by week, by day); the views themselves were checked
- [x] Enlistment approvals: sort by student and by seats left (status filter and subject sort were checked) _(Claude, Dec 22)_
- [x] Approve a request → the class shows on the student's schedule _(Claude, Dec 22)_
- [ ] Reject a request → the student's email and bell, with the reason when one was given
- [x] Approve the whole queue at once _(Claude, Dec 22)_
- [x] Seat cap above the smallest room it meets in, and the *Override* mark _(Claude, Dec 22)_
- [x] The COR PDF: check its subjects, sections, schedule and status _(Claude, Dec 22)_
- [x] A report open on one computer updates when a seat is approved on another _(Claude, Dec 22)_
- [x] Results import: a subject code shared by programs (NSTP, GEDC) goes to the student's own subject _(Claude, Dec 22)_
- [x] Close the term: with the setting off, the card is hidden on the page _(Claude, Dec 22)_
- [ ] Close the term: a Dropped result imported from Excel stays

## 5b. Shift a student to another course (new, Dec 22)
- [x] Edit details → change the Program of a student with results on file → refused, pointing to Shift course _(Claude, Dec 22)_
- [x] Shift course on a student who passed a subject the new course shares → it is listed as carried over _(Claude, Dec 22)_
- [x] A student with a class this term → told to cancel or drop it first _(Claude, Dec 22)_
- [x] Shift → the drawer shows the new program and "Shifted from …"; new papers on the checklist _(Claude, Dec 22)_
- [x] Evaluate transferee: "Shiftee from …", carried-over subjects already Credited; complete it → year level follows _(Claude, Dec 22)_
- [x] The student cannot enlist until it is completed (dashboard step shows); afterwards they are irregular and enlist in the new course _(Claude, Dec 22)_
- [x] Bell notices, audit entry with the reason, old results still on Academic records _(Claude, Dec 22)_
- [x] The Admission Officer does not see Shift course _(Claude, Dec 22)_

## 6. Academic Head
- [ ] Add subjects with units, year, term, delivery, hours, lab room kind and prerequisites
- [x] Create a block **choosing its curriculum** → it shows in Faculty load and on the board (a test block made without a curriculum showed no subjects) _(Claude, Dec 22)_
- [x] Faculty load: the footer shows units against the ceiling, and Save is disabled over the ceiling _(Claude, Dec 22)_
- [x] A pair held by another teacher shows who holds it _(Claude, Dec 22)_
- [x] Copy last year's load: copying itself, with no class getting two teachers _(Claude, Dec 22)_
- [ ] Preferred times: the generated schedule follows them where it can
- [ ] A co-requisite not offered to a block → generating is refused with the reason
- [ ] On the board: drag from the pool, move and resize a class, pick a room
- [ ] Move a class onto a teacher already in use → refused
- [x] The hours tracker shows plotted against required hours _(Claude, Dec 22)_
- [ ] Moving a published class asks first, and the teacher is told too
- [ ] The dashboard load bars for Below average, Overloaded and Unassigned (Balanced and Above were seen)
- [x] The transparency panel says which rules and preferences placed a class _(Claude, Dec 22)_

## 7. Student enlistment (on the page)
- [x] "Your recommended subjects" with the program, year and term _(Claude, Dec 22)_
- [x] Each subject says why it's there, and has one class (day, time, room), with no two overlapping _(Claude, Dec 22)_
- [x] "See your whole curriculum" opens My subjects _(Claude, Dec 22)_
- [x] Another **Preferred block** changes the classes where they fit _(Claude, Dec 22)_
- [x] "No class yet", "Full", and an overlap naming the subject it clashes with _(Claude, Dec 22)_
- [x] A failed subject says "Take again"; a subject that needs it says "Pass … first" with no button _(Claude, Dec 22)_
- [x] "No result on your record" for an earlier subject with no result _(Claude, Dec 22)_
- [x] Before clearing: the buttons are disabled and the reasons are listed above _(Claude, Dec 22)_
- [x] Labels: Regular student, and Irregular student with the credited subjects and units _(Claude, Dec 22)_
- [x] Transferee: "From year 1" marks, with classes from different blocks and years _(Claude, Dec 22)_
- [x] Enroll in all: a class that filled up meanwhile is listed as not requested, with the reason _(Claude, Dec 22)_
- [x] Enroll in all: only one approval email for all the subjects _(Claude, Dec 22)_
- [ ] With automatic approval on: "See your schedule" after Enroll in all opens My schedule with every class
- [x] The section cards show live seats left; "Show every section" can't be requested _(Claude, Dec 22)_
- [ ] A class during OJT duty asks first, and can be requested anyway
- [ ] With automatic approval on: a class during OJT duty, and a student with no record and a missing prerequisite, still go to the Registrar
- [x] Drop an approved class → it asks first, and the class leaves My schedule _(Claude, Dec 22)_
- [ ] All the student's emails arrive: login details, SIS confirmed, reminders, evaluation completed, seat approved / rejected / released, schedule published, class moved

## 8. Faculty member
- [ ] "Preview · not yet published" shows before publishing
- [ ] Notified when the load changes, the schedule is published, and a class is moved
- [x] The dashboard shows this week's classes _(Claude, Dec 22)_

## 9. School Admin
- [x] School years: set one active (create and edit were checked) _(Claude, Dec 22)_
- [x] Buildings and rooms: add with capacity and kind _(Claude, Dec 22)_
- [x] Audit trail: the entries for each area are there (the filters were checked) _(Claude, Dec 22)_
- [ ] Email outbox: sent mail is listed (needs a real mail server)
- [x] Export the semester and settings bundles _(Claude, Dec 22)_

## 10. Super Admin
- [x] Survey: invite by role _(Claude, Dec 22)_
- [x] Survey results: the mean per ISO 25010 characteristic with its meaning, and the comments _(Claude, Dec 22)_
- [ ] User accounts: the roles other than Registrar
- [ ] System parameters: the values not yet tried (enlistment switch, minimum enrollment, engine limits, weights, day start, lab factor, school name)

## 11. OJT Monitoring (not tested by Claude)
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

## 12. Student Clearance (not tested by Claude)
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

## 12b. Settings page (new, Dec 22)
Any signed-in account, avatar menu → Settings. Claude checked these on the test copy; worth trying on a real screen and phone.
- [ ] Appearance → Typeface "System font" → the text changes font; back to IBM Plex Sans
- [ ] Appearance → Line spacing "Relaxed" → paragraphs and table rows get taller
- [ ] Appearance → Underline links → links in a page are underlined without pointing at them
- [ ] Tables (new tab) → Rows per page 10 → Registration (SIS) opens with 10 rows; Auto → back to each table's own number
- [ ] Tables → Striped rows and Sticky headers moved here from Appearance and still work
- [ ] Behavior → Keyboard shortcuts → Ctrl+K, or / outside a box, puts the cursor in "Find a function"; the box shows "Ctrl K"; turned off, both do nothing
- [ ] Notifications → Sound for new notices → a soft chime plays as a sample; with it on, a new notice (for example a student's new SIS) chimes once
- [ ] Notifications → Desktop alerts → the browser asks permission; allow, switch to another tab, and a new notice shows as an alert you can click
- [ ] Behavior → Dialog animation Pop / Slide / Fade / None and Dialog speed → Preview → the box opens and closes the chosen way; open and close a few real dialogs (Edit details, Shift course, a delete confirm)
- [ ] Any save or delete → the pop-up in the corner has the SEN-GEN look (icon in a circle, title, message) in light and dark, glides in and fades out
- [ ] Notifications → Pop-up for new notices → Preview; with it on, a new notice while you are on any page pops up and opens when clicked
- [ ] Behavior → Countdown bar off → pop-ups have no bar

## 12c. OJT and Clearance overviews (new, Dec 23)
- [ ] Any staff or student account → the main Dashboard has no "OJT and clearance" row, and "Your work today" lists no OJT or clearance items
- [ ] Academic Head → OJT Monitoring → **OJT overview** (top of the group) → OJT items waiting, the OJT cards and the group's pages; no clearance cards
- [ ] Faculty member made OJT Coordinator → OJT overview and OJT monitoring both show; a faculty member who is not a coordinator sees neither
- [ ] Super Admin → OJT overview opens; School Admin → no OJT page in the sidebar, no OJT card anywhere, and typing /ojt/home goes back to the Dashboard
- [ ] Registrar, Admission Officer, Academic Head → Student Clearance → **Clearance overview** → clearance items waiting and clearance cards only
- [ ] Cashier → the Dashboard is the Clearance overview (signing queue card and the clearance pages)

## 13. Android app
- [ ] Download and install the APK from the SEN-GEN app page
- [ ] Sign in as a student → the same pages as the website; a staff account is refused
- [ ] When a newer release is published, the app offers the update
