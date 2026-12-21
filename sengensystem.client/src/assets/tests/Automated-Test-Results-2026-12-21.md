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

**Round 1 found no faults. Round 2 found one, now fixed, and two gaps waiting for your decision** (see Round 2).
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

## Not covered by this run

Everything else in the checklist, notably: two-factor codes, email links (password reset, email change, survey),
arriving emails, Excel imports, the contents of PDFs, schedule generation, the schedule board, faculty load, publishing,
transferee evaluation, prerequisites and co-requisites, OJT and Clearance, and the Android app. The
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
