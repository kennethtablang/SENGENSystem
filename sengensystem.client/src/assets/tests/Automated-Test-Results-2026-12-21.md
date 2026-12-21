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

**Round 1 found no faults. Round 2 found one, now fixed, and two gaps waiting for your decision. Round 3 found four, all fixed. Round 4 found none** (see Rounds 2 to 4).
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
- SEN-GEN has no evaluation PDF; the checklist line asking for one was noted.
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
