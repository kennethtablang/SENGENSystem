# Checks run by Claude: Dec 21, 2026

Run on version-2.1 (commit `46092f3`), on a throwaway copy of the local `SENGEN` database. The real database was not
changed. Each check calls the server or opens the page the way the checklist describes, then compares the answer with
the **→ expected** part of `SEN-GEN-Testing-Checklist.md`.

**What these checks cannot replace:** they read what the server answers and what the page shows. They do not judge
whether a page is easy to use, whether an email really arrives in an inbox (no mail server on the copy), or anything
printed. Those stay for you to check by hand.

## Result

| Part | Checks | Passed | Failed |
|---|---|---|---|
| Every page of every role (10 accounts, 206 page visits) | 206 | 206 | 0 |
| Sign-in, passwords and accounts | 16 | 16 | 0 |
| Who can open what (server refuses the wrong role) | 23 | 23 | 0 |
| SIS, term activation, student numbers | 14 | 14 | 0 |
| Seat requests, recommended subjects, approvals | 22 | 22 | 0 |
| Seat cap, pre-authorization, editing a confirmed SIS | 9 | 9 | 0 |

**Round 1 found no faults. Round 2 found one, now fixed, and two gaps waiting for your decision. Round 3 found four, all fixed. Round 4 found none. On Dec 22 the two that waited for a decision were fixed** (see Rounds 2 to 5).
Some first runs failed because of mistakes in my own scripts (wrong field names,
or the server's sign-in limit being reached by the script itself). Those were fixed and run again; only the final runs
are counted. The checks also showed **7 lines in the checklist that described an older version of the rules**. Those
lines are corrected (list at the end).

## 1. Every page

Each role's sidebar pages were opened in turn: Super Admin, School Admin, Registrar, Admission Officer, Academic Head,
Cashier, Faculty Member, and three students (regular, transferee, one with OJT). Light theme for the students, faculty
and cashier; dark theme for the office roles. On each page the run looked for:

- script errors and console errors: **none**
- failed calls to the server: **none**, except the expected "no record" answer to My SIS for the School Admin and the
  Super Admin, who have no SIS. The page shows "No registration is linked to your account."
- pages sent elsewhere, error screens or empty pages: **none**
- pages that scroll sideways on a phone (390 px wide): **none**
- bright white cards in dark theme: **none**

Checklist items covered: *Across every page* (phone size), ALL-05, ALL-06 (dark theme).

## 2. Sign-in, passwords and accounts

| Checklist | Check | Answer |
|---|---|---|
| ALL-01 | Wrong password | Refused: "Invalid email or password." |
| ALL-01 | Unknown email | The same message, so nobody can tell which emails have accounts |
| ALL-01 | 5 wrong passwords, then the right one | Locked: "This account is locked for 15 more minutes…"; the right password is refused too |
| ALL-01 | More than 20 sign-ins in a minute from one computer | Refused with "too many requests" |
| ALL-01 | Deactivated account | Refused with the same message as a wrong password |
| ALL-01 | Audit trail | The failed sign-ins are listed |
| STU-01 | New student from the SIS | Must change the temporary password (checked in the database) |
| ALL-02 | Forgot password, real and unknown email | Identical answer for both |
| ALL-02 | Reset link that was never issued | "This reset link is invalid or has expired…" |
| ALL-02 | New password of 7 characters; with no digit | Both refused |
| ALL-03 | Change password while signed in on a second browser | The second one is signed out: "Your password was changed — sign in again with the new one." |
| ALL-03 | Old and new password afterwards | Old refused, new works |
| User accounts | Super Admin creates an account | Created |
| User accounts | Same email again | "An account with this email address already exists." |
| User accounts | Academic Head, School Admin create an account | Both refused (Super Admin only) |
| User accounts | Super Admin deactivates themself | "You can't deactivate your own account." |

## 3. Who can open what

With no sign-in, the server refuses everything. Each of these was refused (403):

| Role | Refused |
|---|---|
| Student | users, enlistment approvals, system parameters, audit trail, the SIS list |
| Faculty Member | the SIS list, enlistment approvals, asking for a seat |
| Cashier | enlistment approvals, users, clearing a student for enlistment |
| Admission Officer | system parameters, users |
| Registrar | system parameters, audit trail |
| Academic Head | audit trail, users |
| School Admin | changing a system parameter, creating an account |

And these were allowed: Registrar → enlistment approvals; Admission Officer → term activations; Super Admin → users;
School Admin → audit trail; Student → recommended subjects.

## 4. SIS, term activation, student numbers

| Checklist | Check | Answer |
|---|---|---|
| GST-01 | Empty form | Refused; 22 fields named |
| GST-01 | Bad email and impossible date | Both fields named with what is wrong |
| GST-01 | Terms not accepted | Refused |
| GST-01 | Complete form typed in small letters | Saved with registration number 2026-0000NN; the name is stored in capitals; year level 1; 4 papers on the ITP checklist; a login with a forced password change |
| GST-01 | Same email again, typed in capitals | "This email is already registered to the system." |
| GST-01 | Same name and birth date, other email | Saved |
| REG-01 | The Registrar's list | Both look-alike records counted as look-alikes (the tag is no longer shown on the page, FR-SIS-14) |
| REG-01 | Select several → Confirm on the two | Both skipped: "Same name and date of birth as 2026-0000NN. Open the record to compare…" |
| GST-01 | Stage Enrollment closed | "Enrollment for AY 2026-2027 First Semester has closed…" |
| GST-01 | Stage Preparation | "…is still in preparation — registration has not opened yet…" |
| GST-02 | Wrong last name | "We couldn't find a matching student record…" |
| GST-02 | Right number, last name in small letters | The student, the term and the year level shown |
| GST-02 / REG-14 | Registrar closes the window, same lookup | "Term activation is currently closed…" |
| ADM-04 | Student number another student has | "Student number … is already recorded against another registration." |

## 5. Seat requests, recommended subjects, approvals

Student: the sample regular first-year ITP student.

| Checklist | Check | Answer |
|---|---|---|
| Recommended subjects | The list | Labeled regular, block A, 5 subjects, each with one class |
| STU-08 | Reserve one seat | "Seat requested for CITE1001 … awaiting Registrar approval." |
| STU-08 | Same section again | "You already have a request for this section." |
| STU-08 | Other section of the same subject | "You already have a Requested request for CITE1001 in section ITP-1A-CITE1001." |
| STU-08 | A 2nd-year subject | "CITE1009 is not one of your subjects this term. You are taking the ITP 1st year First Semester subjects…" |
| STU-08 | Two requests for one seat at the same moment | Only one request exists |
| STU-08 | Unit ceiling set to 3 | "This would put you at 12 units, over the 3-unit enlistment ceiling. Drop a subject first." |
| STU-08 | Enlistment switch off | "Online enlistment is paused. Please check back once the Registrar reopens it." |
| STU-08 | Switch back on, same request | Requested |
| REG-06 | Registrar approves | Approved |
| REG-06 | Registrar rejects with no reason | Rejected (the reason is optional) |
| Enroll in all | 4 remaining subjects in one action | "Your subjects: 4 waiting for the Registrar." with a line for each subject |
| Enroll in all | A class that no longer exists | "Your recommended classes have changed. Reload the page and try again." |
| Automatic approval | Switch turned on: a request made before | Still waiting for the Registrar |
| Automatic approval | A new request that passes every check | "You have a seat in STIC1001 (ITP-1A-STIC1001)." and Approved |
| STU-10 | Drop an approved class while enlisting | Dropped |
| STU-10 | Drop an approved class after enlistment closed | "You can no longer drop this class yourself… Ask the Registrar" |
| STU-09 | Cancel a pending request | Cancelled |
| STU-09 | Cancel one already decided | "This request is already Rejected — there is nothing to withdraw." |
| STU-09 | Cancel a pending request after enlistment closed | Cancelled (allowed in any stage) |
| System parameters | The three automatic switches on your database | All off |
| System parameters | Settings after the checks | Put back: no ceiling, switch on, automatic approval off |

## 6. Seat cap, pre-authorization, editing a confirmed SIS

| Checklist | Check | Answer |
|---|---|---|
| REG-07 | Academic Head raises a section to 41 | "The institutional seat cap is 40 per section… ask the Registrar to override the cap." |
| REG-07 | Registrar raises it to 45, no reason | "Give a reason for the override." |
| REG-07 | Registrar raises it to 45 with a reason | Saved |
| REG-07 | 0 seats | "Capacity must be at least 1 seat." |
| ADM-06 | Clear a student whose SIS is not confirmed | Refused, listing each reason: SIS not confirmed, and each missing paper by name |
| ADM-06 | Select 3 not-ready students → clear | None cleared; each listed with its reasons |
| ADM-06 | Cashier tries | Refused |
| STU-03 | Confirmed student changes the mobile number | Saved; still Confirmed |
| STU-03 | The same save sends a new program and email | Both ignored |

## Round 2

Run on a fresh copy, with the page server and a separate headless Chrome. About 95 more checks: papers and
reminders, automatic clearing, term activations, academic setup, the Registrar's work (corrections, rejecting and
restoring, two approvals racing for the last seat, bulk approval, staff drops, seat counts, the COR, every report and
its .xlsx), academic records and closing a term, role access, profile, notifications, and checks that only show on
the page (capital letters, the address picker, unsaved-work questions, sorting, the keyboard, dark dialogs, settings
kept after a reload, signing out).

### Problems found

| # | Where | What happened | Now |
|---|---|---|---|
| 1 | ALL-08 Sign out | After signing out, the browser's Back button brought back the student's dashboard from its memory: "Welcome back, Andrea Mae", the student number and the papers. On a shared lab computer the next person could read it. | **Fixed:** a page brought back from the browser's memory is hidden and reloaded when the sign-in has changed. Checked again: Back now shows the landing page. `AuthContext.jsx`, CHANGELOG line under Fixes. Not committed. |
| 2 | REG-01 | The program and student type cannot be changed by anyone after the SIS is sent. The Registrar's drawer shows them read-only and the server ignores them. Use cases REG-01 and STU-03 say the Registrar corrects them; FR-SIS-17 only promises the "SIS details" and the email. | Waiting for your decision |
| 3 | REG-13 | The Academic Head can save a student's academic record. FR-ENL-15 says the Registrar maintains it, and the code's own comment says the Head is there to read it. | Waiting for your decision |

### Not problems, but different from the checklist (lines corrected)

- The SIS **Submit** button is not disabled before the terms are accepted; pressing it says "You must read and accept the terms and conditions to register."
- **Reject** in the SIS drawer works in one click, with no reason box. The "Cancel in the reason box" fix of Dec 20 is for term activations, and works there. On Enlistment approvals the button in the reason box is **Back**, and it does not reject.
- The automatic clearing runs when a paper actually **changes** (or the student opens Subject enlistment), not when the same status is saved again.

### Passed in round 2

Papers: an ITP student is asked only the 4 ITP papers; a status a paper does not accept is refused; Mark all received
records every missing paper; reminders queue one email per incomplete student. Clearing: a revoked student is not
cleared again automatically and cannot ask for a seat; with automatic clearing on, a confirmed student is cleared when a
paper changes; with it off, nobody is. Term activation: lookup by registration number; a request is Pending; a second is
refused; a changed year level is approved while the window is closed and is audited; opening and closing the window is
audited. Setup: deleting a school year, semester, room or building in use, archiving the active term, a second First
Semester, a second curriculum for the same year, a duplicate subject code and deleting a used subject are all refused
with the right reason; setting an earlier stage and advancing are seen by students and audited; an audit entry cannot
be deleted. Registrar: rejecting hides a SIS from the queue and search, the Rejected view shows it, Restore brings it
back; two Registrar sessions approving the last seat at once give it to one; a bulk selection skips the full section
with its reason; a staff drop releases the seat and the student's bell says so; a changed seat count is listed and
corrected; the COR downloads for the Registrar and the student and is refused to another student; the prospectus
downloads; the five reports open and export as .xlsx, and the semester bundle downloads. Records: a Failed result is
saved; closing the term is refused while off and while enlisting, previews, records 21 Passed for 8 students, keeps
the Failed one, and has nothing left the second time. Role access: clearing Enlistment approvals for the Registrar
refuses them until ticked again; ticking Audit trail for the Cashier opens only that, and the change is audited; User
management cannot be given away. Profile: a name change is saved; an email already in use is refused. Notifications:
marking one and then all read. Pages: Sign in on the landing page; capital letters as you type; the address picker
waits for the province; leaving a half-filled SIS asks first; Escape on a typed dialog asks first and a second Escape
closes only the question; a dark dialog is dark; Dark theme stays after a reload; What's new has no Staff section for
students; sorting a column; opening a row with Tab and Enter; Cancel and Back in reason boxes do not reject.

## Round 3

Fresh copies again, about 75 checks: prerequisites, co-requisites, overlaps and seat caps; the transferee credit
evaluation; class sections, faculty load and time preferences; generating, finalizing, publishing and amending the
schedule; the faculty loading reports; the requirements catalog; and the three Excel imports (papers checklist, results,
official student numbers). After the fixes, all 483 server tests pass.

### Problems found (all fixed, not committed)

| # | Where | What happened | Fix |
|---|---|---|---|
| 4 | REG-04 | The page locks a completed evaluation, but the server still saved changes sent straight to it, even setting subjects back to undecided, with no reopen and nobody told. | Saving a completed evaluation is refused: "This evaluation is completed. Reopen it to make a correction." Reopen, change and complete still work. `TransfereeEvaluationEndpoints.cs` |
| 5 | AH-09 | My schedule did not mark a class that was moved after publishing. Use case STU-13 promises the mark; only the COR printed it. | My schedule now says **Changed** on the class, in the day list and on the calendar. `MyScheduleEndpoint.cs`, `SchedulePage.jsx` |
| 6 | AH-06 | Time slots run until 9 pm, but the board and My schedule calendars stopped at 6 pm, so an evening class was not on either. | Both calendars run to the end of the latest class. `calendarUtils.js`, `SchedulePage.jsx`, `ScheduleBoardPage.jsx` |
| 7 | ADM-01 | A second requirement could be given the name of one in use. A checklist would list it twice, and the import, which reads columns by heading, could not tell them apart. | Refused, whatever the capitals: "A requirement named … is already in use." An archived paper may still share a name. `RequirementsEndpoints.cs` |

Each fix has a line under Fixes in CHANGELOG.md.

### Different from the checklist (by design)

- A co-requisite pair is shown as Ready on the recommended list when both are recommended together. **Enroll in all** sends them in the right order even if the dependent one comes first.
- Co-requisites and prerequisites are only enforced for a student with something on record (a result or a credit evaluation). A student with nothing on file is not locked out, as the code explains.
- Reopening an evaluation stops the student enlisting with "You are not yet cleared to enlist." (the reason is the reopened evaluation).
- Archiving a requirement keeps it on checklists that already have it, as history, and stops it reaching new ones.
- An import never lowers a paper (original to photocopy) unless **allow lowering** is chosen.
- ~~SEN-GEN has no evaluation PDF~~ Wrong: it has one (**Download sheet (PDF)** on a completed evaluation). Corrected on Dec 22, when it was downloaded.
- The official student number import belongs to the Admission Officer; the Registrar is refused.

### Passed in round 3

Enlisting: asking for the dependent of a co-requisite first is refused ("request a seat in CITE1001 first"); in order
both are requested; rejecting or dropping the first while the second is held is refused, for the student and the
Registrar; a class at the same time as one held is refused naming it and the time, and the list recommends another class
that fits; a subject whose prerequisite was failed is Locked with "Pass CITE1001 first.", asking anyway is refused and
audited, and the failed subject is offered again. Seat caps: lowering below the seats taken is refused; a full section
refuses the student; a waiting request is refused while full, then approved after the cap is raised by one.
Evaluation: a transferee's curriculum opens term by term, all undecided; a new student is refused; credits with the old
subject and grade are saved and kept; a decision that does not exist and a subject outside the curriculum are refused;
completing with 13 undecided says so; year 9 is refused, year 2 is saved; completing is audited; reopening stops the
student enlisting; completing again lets them enlist, marks them irregular and sends a bell notice. Faculty load: a load
over the ceiling and a class held by another teacher are refused; the copy preview answers; preferred times are saved,
and a window ending before it starts is refused. Scheduling: generating over a published schedule asks first; arrangement
7 places all 26 meetings with no room, teacher or block overlap and every lab in a lab, the score is shown, and
arrangement 7 again gives the same schedule while 8 gives another; publishing before finalizing is refused; finalizing
locks the board and the generator, reopening unlocks them; moving a class onto a booked room or to a Sunday is refused
with the reason; after finalizing the preview counts 26 classes, 6 teachers and 11 students, and publishing queues 17
emails; moving a published class marks it amended, queues 5 emails and puts "moved from Friday 13:00–16:00 … to
Saturday 18:00–21:00" on the student's bell; the COR downloads. Reports: the teacher's Confirmation of Faculty Loading,
the consolidated loading (PDF and Excel), the bulk ZIP, the teacher, block and room grids all download. Catalog: a paper
for ITP new students only reaches only them; a paper with no student type is refused; renaming and the two switches are
saved; a certificate of grades is then accepted. Imports: the papers checklist exports, and importing it back matches
every student by registration number, lists the unknown name and leaves it out, saves only the raised paper, and refuses
a .txt file; results: two good rows saved and three bad ones listed with their reasons, and the same file again adds
nothing; student numbers: the preview saves nothing and lists a student who already has a number, an unknown row and a
number already used, then confirming saves only the new one.

Small things seen, not changed: a results row for an unknown student also says its subject is unknown, though CS101
exists; importing the same results again reports the rows as Updated rather than unchanged.

## Round 4

A fresh copy, about 30 checks: accounts and passwords, two-factor sign-in, email change, user management, system
parameters, the work-today panel, linking a student record, bulk term activation and clearing, the email outbox, bug
reports, the evaluation survey, the faculty schedule, and rolling over to the next semester. **No faults found.**

**How the emailed links and codes were checked.** The copy has no mail server, and account emails (the temporary
password, reset links, two-factor codes, the email-change link) are sent at once rather than through the outbox, so
they could not be read. SEN-GEN keeps only a fingerprint of each link and code, so on the copy the check put the
fingerprint of a code it chose in its place and used that code. This proves the links and codes work; it does not show
the emails themselves, which still need checking with real mail.

### Passed in round 4

- **Temporary password:** a SIS makes a login that must change its password; signing in with it opens nothing else
  ("Set a new password before continuing"); a 7-character password and one with no digit are refused; after the change
  the old password no longer works.
- **Forgot password:** the same answer for a known and an unknown email; the link sets a new password; a second use and
  a wrong link are refused.
- **Email change:** the email changes only after the link is opened; then you sign in with the new one.
- **Two-factor:** turning it on needs the emailed code; sign-in then asks for a code; a wrong code is refused with the
  attempts left; a new code can be asked for; the right code signs in; turning it off needs the right password.
- **User accounts (Super Admin):** a weak password and a used email are refused; an account is created, edited, given a
  new role, has its password reset (no forced change), is deactivated, which also ends its open session, and is
  reactivated; you cannot deactivate yourself or the last School Admin.
- **System parameters:** the unit ceiling is saved and audited; lowering the seat cap below the sections reports how
  many are above it and changes none of them; the three automatic switches are off by default.
- **Your work today:** the Registrar's counts match the lists they open; a faculty member has no queues.
- **Linking a record:** a wrong date of birth is refused without saying which fact is wrong; a record linked to someone
  else is refused; the right number and date of birth link it, when the account email matches the SIS.
- **Term activation:** approving two at once approves the one with the same year level and leaves the changed one, with
  the reason; rejecting keeps the reason.
- **Clearing:** "select all" on 21 students clears only the 2 that are ready and names the reason for each of the rest.
- **Email outbox:** failed mail is listed with its error, and Retry queues it again.
- **Bug reports:** a student's report appears for the School Admin.
- **Survey:** an invitation link opens without signing in; every item must be answered; the answer is thanked, counted,
  and a second answer is refused ("already been answered").
- **Faculty:** My schedule shows the teacher's classes with block, room, time and seats.
- **Roll over:** activating the next semester leaves only it active, the queues follow it, and settings stay the same;
  the old term can then be archived, and its schedule is read-only.

### Seen, not a fault

- Some refusals say only "One or more validation errors occurred." at the top, with the rule given beside the field
  (password rules, user edits). The page shows the field messages.
- An unknown student number on the link card is told the number was not found, while a wrong date of birth is not told
  which fact is wrong.
- Editing a user needs every field sent, as the page does.

## Round 5 (Dec 22): the fixes

The two problems that waited for a decision were settled by the use case descriptions and fixed:

- **Problem 2, REG-01:** the use case says the Registrar "corrects any field, including program, student type and
  email", and that a changed program moves the checklist and subject plan with it. The Registrar's **Edit details**
  now has Program and Student type; the Admission Officer does not get them. A change adds the papers the new
  program or type asks for (papers that no longer apply are hidden, not deleted). It is refused while the student
  has classes requested or enlisted, and while their credit evaluation is completed (reopen it first). An unfinished
  evaluation is cleared, since it was read against the old curriculum.
- **Problem 3, REG-13:** the use cases give the Academic Head *view* of academic records (AH-14). Their sheet is now
  read-only, with no import or close-term card, and the server refuses their saves, imports and term closing.

Also changed:
- Lowering the seat cap now **lists** the sections above it (section, subject, term, seats, taken), instead of
  only counting them. Archived terms are left out, since their sections can no longer change.
- Importing the same results again reports the rows as **already on file**, not "updated".
- A class section can no longer be made for a course with no curriculum. (The block in round 3 that showed no
  subjects was made by the check itself for "BSIT", which SEN-GEN does not have.)

Checked by 6 new server tests (all 489 pass) and on the page, on a fresh copy: the Registrar changed a new ITP
student to an HRS transferee, and the drawer showed the transcript and honorable dismissal instead of the Form 138
and good moral; the Admission Officer sees no such fields; the Academic Head's records open read-only; the seat
cap card listed all 24 sections above 30; the evaluation PDF downloaded (46 KB).

## Round 6 (Dec 22): shifting to another course (new, REG-15)

New function, FR-SIS-22: **Shift course** in the Registrar's registration drawer. Checked by 3 new server tests
(subjects carry over by subject or code, a transferee's credits follow, the evaluation queue lists the shiftee, they
cannot enlist until it is completed, the Admission Officer is refused, seats and an unconfirmed SIS stop it, a plain
program correction is refused once results are on file) and on the page, on a fresh copy, with the one confirmed
student who had results on file (Gamma Enlistee, ITP, passed IT103):

| Check | Result |
|---|---|
| The drawer has Shift course; the dialog offers HRS and HRA and the open terms | PASS |
| With two seats this term → "cancel or drop them first", Shift course disabled | PASS |
| Seats cancelled on the copy → the preview shows what carries over (0: HRS has no IT103) | PASS |
| Shift course stays disabled until a reason is given | PASS |
| After the shift the drawer shows HRS, "Shifted from ITP"; the history row has the reason | PASS |
| Evaluate transferee lists the student as a shiftee from ITP, evaluation Pending | PASS |
| The Admission Officer's drawer has no Shift course | PASS |
| The student's dashboard: "Get your credits evaluated. The Registrar rules on which of your ITP subjects count in HRS." | PASS |

## Round 7 (Dec 22): the pages

Run in a browser on a fresh copy, as each role, on the items earlier rounds had left for checking on the page.
Students as in the checklist: **A** a regular first-year ITP student, **B** an evaluated second-year transferee who owes one
first-year subject, **C** a second-year student who failed STIC1001 last year and has no result for NSTP1009. Published
classes for ITP years 1 and 2 were added to the copy first. The PDFs were read as text.

| Part | Check | Result |
|---|---|---|
| 1 | Each role's own dashboard; the same enrollment stage at the top for every role | PASS |
| 1 | Your work today: each link opens its page with the same number of rows | **FAIL → fixed** (problem 10) |
| 1 | Density, motion, 12-hour time and stripes take effect at once and stay after a reload | PASS |
| 1 | Dark theme: the drawer, its form fields and a dialog are dark | PASS |
| 1 | Phone, 390 px: 14 pages, 134 buttons, nothing off screen or covered, no sideways scroll | PASS |
| 1 | A notice opened from the bell goes to its page | PASS |
| 3 | My SIS: mobile and address corrected and saved; a rejected SIS is locked | PASS |
| 3 | Papers that gate clearing are marked; dashboard steps; the transferee's extra step | PASS |
| 3 | My subjects lists this term's subjects | **FAIL → fixed** (problem 11) |
| 4 | Mark all received: the dialog names the papers, all are recorded, the completion rate goes up (55.6% → 61.1%) | PASS |
| 4 | An assigned student number shows on the student's record card | **FAIL → fixed** (problem 12) |
| 4 / 5 | PDFs: COR, evaluation sheet, the student's curriculum, the ITP year-1 prospectus | PASS |
| 5 | Evaluation: Credit all and All to take on a block | PASS |
| 5 | Published schedule by class, by week and by day | PASS (printing not tried) |
| 5 | Approvals: status filter, sort by subject, a student's whole load, the whole queue | PASS |
| 6 | Hours tracker, load bars (Balanced and Above), transparency panel | PASS |
| 7 | Recommended subjects: program, year and term; reasons; one class each, no overlap; Preferred block; link to My subjects | PASS |
| 7 | "No class yet", "Full", and CITE1009 marked "at the same time as CITE1001" | PASS |
| 7 | Student C: STIC1001 "Take again", STIC1005 "Pass STIC1001 first" with no button, NSTP1009 under "No result on your record" | PASS |
| 7 | Not cleared: the list shows, the buttons are disabled, the reason above | PASS |
| 7 | Regular and Irregular labels; "From year 1" with a class from block 1-B | PASS |
| 7 | Enroll in all with a class filled meanwhile: "4 waiting for the Registrar, 1 not requested. STIC1001: This section is already full." | PASS |
| 7 | One approval email for the subjects approved together | **FAIL → fixed** (problem 8) |
| 7 | Live seats left (39 of 40); "Show every section" cannot be requested | **FAIL → fixed** (problem 9) |
| 7 | Drop an approved class: asked first, seat back, gone from My schedule | PASS |
| 8 | Faculty dashboard: this week's classes and hours | PASS |
| 9 | School year created and renamed; room added with capacity and type; audit trail by user and date; both bundles | PASS |

The five faults are problems 8 to 12 of the checklist; each was fixed and checked again on the page:
- **Approve all** sent one email per subject. It now sends one email per student listing the seats, the same one
  automatic approval sends ("5 Slots Approved").
- **Show every section** offered Request seat on cards the server would refuse. A subject outside the student's own
  now says "Not one of your subjects", and another section of a subject they hold says "Your seat is in ITP-1A-…".
- **Your work today**: "transferees to evaluate" opened every evaluation. It now opens the new *Not completed* view
  (not started and in progress), the same count as the link.
- **My subjects** had only the two PDF buttons. It now lists this term's subjects (use case STU-06): back subjects
  marked "From 1st year", repeats "Take again", each with its status, and nothing passed or credited.
- **Student number**: the number was saved but no student page showed it. It now shows as Student ID on Document
  requirements, My subjects and the dashboard.

Server tests added for the first three (one email per student; sections outside the student's subjects; the count
equals the not-completed view). The scripts' own mistakes were rerun and are not counted (a field read from the wrong
list, a search typed but not sent, Windows line endings in the database answers).

## Round 8 (Dec 22): the rest of the pages

Run in a browser on a fresh copy, with mail turned off so that the outbox holds every message. Same students as round 7;
student C was shifted from ITP to HRS in this round.

| Part | Check | Result |
|---|---|---|
| 1 | Sign-in limit: the 21st attempt in a minute is refused, and the page says to wait | PASS |
| 1 | Two-step sign-in and email change when mail cannot be sent | **FAIL → fixed** (problem 13) |
| 1 | Two-step code emailed, wrong code refused, new code; email changes only once the link is opened (server tests with working mail) | PASS |
| 1 | The bell goes from 0 to 1 without a reload | PASS |
| 1 | Survey link opens signed out, English and Filipino, rated and thanked; the link works once | PASS |
| 2 | Landing page sample schedule flags an overlap; Reset clears it | PASS |
| 3 | First sign-in with a temporary password: only the change-password page opens (server 403) until it is done | PASS |
| 3 | Claim card: a wrong date of birth and a wrong email get the same message | PASS |
| 4 | Requirements: rename, required before pre-authorization, certificate of grades allowed | PASS |
| 4 | Requirements: reorder | **FAIL → fixed** (problem 16) |
| 4 | Term activation: approve (year level 2), reject with a reason | PASS |
| 4 | Revoke a clearance: asks first; then enlisting is refused; audited | **FAIL → fixed** (problem 15) |
| 5 | SIS queue is this term's; a search finds older terms; program, type and email corrected, checklist follows | PASS |
| 5 | Confirm emails the student | **FAIL → fixed** (problem 14) |
| 5 | Seat request rejected with and without a reason: email and bell | PASS |
| 5 | Seat cap past 40: refused for the Academic Head, allowed for the Registrar with a reason, marked Override | PASS |
| 5 | Academic records: the Academic Head reads but cannot save; shared NSTP/GEDC code imported; re-import updates the row | PASS |
| 5 | Closing a term turned off: card hidden, server refuses | PASS |
| 5 | Shift course: preview of carried subjects, drawer, shiftee queue, enlisting blocked until evaluated | PASS |
| 5 | Shiftee evaluation: decide the rest, save and complete | **FAIL → fixed** (problem 17) |
| 5 | After the evaluation: irregular, HRS subjects recommended; notices, audit with the reason, ITP results kept | PASS |
| 6 | Faculty load: units against the ceiling, Save off above it, held pairs show the holder, copy last year's load | PASS |
| 6 | Faculty: My schedule shows the published week; notices for load, publishing and a moved class | PASS |
| SA | School years: delete in use refused; set active (then back) | PASS |
| SA | User accounts of 8 roles: create, edit, reset, deactivate, reactivate | PASS |
| SA | Parameters: seat cap conflicts listed; values kept after a reload and audited | PASS |
| SA | Audit trail: every kind can be filtered; no edit or delete (405) | PASS |
| SA | Email outbox: filters, failed banner, Retry | PASS |
| SA | Survey: sent by role (16 students, no staff); results with rate, means and meanings per characteristic, comments | PASS |

Server tests: 5 new (reorder, emailed code ×3, one confirmation email), and the shiftee save and completion added to the shift test. The full run also found that a second start of the server stopped on an old semester without a school year whose term the active year already had; the start-up repair now leaves such a semester as it is.

Observed, not changed:

- A returning student activated for a new term keeps last term's SIS record, so they are missing from this term's
  SIS queue, pre-authorization and document lists, and are found only by search.
- Approving one term activation sends its email at once instead of through the outbox, so a failed email is not retried.
- With several pages left open, the server slowed down a lot (the dashboard figures took up to 25 seconds); with one page open, 4 seconds.

## Round 9 (Dec 22): more of the pages

A fresh copy again, mail turned off. Three seat requests were added for the approval check: one that fits, one for a
section made full, and one that overlaps a class the student holds.

| Part | Check | Result |
|---|---|---|
| Setup | Active term with two semesters, rooms with labs, curricula for years 1–2 with prerequisites, faculty loads | PASS |
| Setup | Blocks for the active term: only BSCS and BSIT have blocks on this data | note |
| 2 | Term activation when the receipt cannot be emailed | **FAIL → fixed** (problem 18) |
| 2 | SIS submitted when the emails cannot be sent (server test; the form was not filled in on the page) | **FAIL → fixed** (problem 18) |
| 4 | Remind one student: one email naming only the papers that apply and are missing | PASS |
| 4 | Mark all received leaves papers that do not apply (a transferee paper, the health papers ITP does not ask for) | PASS |
| 5 | Enlistment approvals: sort by student and by seats left, both ways | PASS |
| 5 | Approve a selection: the full section and the clash are skipped, each with its reason | PASS |
| 5 | Enlistment results report updates live (1 → 2 seats) when a seat is approved elsewhere | PASS |
| 6 | Create ITP 1-A and 1-B with the curriculum chosen → offered in Faculty load, listed on the board | PASS |
| 6 | Board: dragging onto a booked room is refused with the reason; dragging a published class warns first | PASS |
| 7 | Automatic approval: Enroll in all → "See your schedule" → My schedule shows all five classes | PASS |
| FAC | My schedule: seats in the hover box; "Preview · not yet published" while unpublished | PASS |

Server tests: 1 new (the SIS answer says whether each email went, with and without mail).

## Round 10 (Dec 23): imports, printing, notices and the timetable check

The same copy the user tests on. Two results added by the first upload were removed again afterwards.

| Part | Check | Result |
|---|---|---|
| 3 | Results file uploaded twice: the second reports 2 unchanged and adds nothing | PASS |
| 3 | Checklist import: a row with only the Student ID, and a row with only the name, are both matched; the preview saves nothing | PASS |
| 3 | After the term is closed: one result Failed by hand, one Dropped by Excel import; closing again keeps both (server test) | PASS |
| 1 | Help & about against the system | **FAIL → fixed** (problem 21) |
| 5 | Print the published schedule: the page alone, every row, in time order | **FAIL → fixed** (problem 19) |
| 6 | Generate with a block offered a subject but not its co-requisite → refused with the reason (server test) | PASS |
| 6 | Finalize or publish a timetable with a room or teacher booked twice | **FAIL → fixed** (problem 20) |
| 7 | Emails queued: schedule published (student and teacher), document reminder naming the paper (server tests) | PASS |
| 7 | Bell notices: seat released with the reason, credit evaluation completed (server tests) | PASS |

Server tests: 7 new (results kept on re-closing, schedule-published, reminder and seat-released notices, the
co-requisite refusal, and the clash check at finalize and at publish), and one test extended (the evaluation notice).

The clash check found 13 double-bookings among the classes already published in the local SENGEN database, placed in
July by an earlier version. They are not changed: they do not block a new draft, and they are moved apart on the board.

## Not covered by this run

Everything else in the checklist, notably: the emails themselves (wording and arrival, with real mail), the contents
of PDFs, dragging on the schedule board, whether the generator follows preferred times, the live report update across
two computers, language switching on the survey, OJT and Clearance, and the Android app. The
recommended subjects for a transferee, closing a term, and the other 2.0/2.1 functions were checked earlier, on Dec 21,
when they were built.

## Checklist lines corrected

| Where | Was | Now |
|---|---|---|
| ALL-01 | "more than 20 times in a minute → told to wait" | Also: 5 wrong passwords lock the account for 15 minutes |
| GST-01 | Look-alike flagged to the Registrar | Saved; the tag is no longer shown (FR-SIS-14 withdrawn) |
| STU-03 | Read-only after confirmation | Still editable after confirmation (FR-SIS-13); only a rejected SIS is locked |
| REG-01 | "their SIS becomes read-only" | Removed |
| REG-06 | Reject with a reason | The reason is optional |
| AH-13, SA-05 | Academic Head and School Admin manage accounts | Super Admin only (FR-AUTH-07); moved to part 10 |
| SA-04 | School Admin sets the system parameters | Super Admin only; moved to part 10 |

**Requirement text out of date:** FR-PARAM-01 in `RequirementsSpecifications.md` still says "The School Admin shall
maintain the … parameters". The page and the server were made Super Admin only on Dec 3, 2026 (commit `3dd45d9`).
