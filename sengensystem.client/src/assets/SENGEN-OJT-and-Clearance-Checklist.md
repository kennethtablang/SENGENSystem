# SEN-GEN OJT Monitoring & Student Clearance — Implementation Checklist

Tracks every requirement in `SENGEN-OJT-and-Clearance-Requirements.md` against what is built.
Tick a box when the item is done **and** checked in the running app.

**Legend:** `[x]` done · `[~]` partly done (see note) · `[ ]` not started · `n/a` does not apply yet

_Last reviewed: December 19, 2026, thirteenth pass (branch `version-2.0`). All 541 automated tests pass._

---

## 1. Still to do — in suggested order

### A. Before calling it finished (blocking)

- [x] **Layout review (Dec 18, 2026).** The OJT and clearance pages were opened with sample records at desktop and 360 px widths in headless Chrome and their layouts fixed: phone tables become blocks with every button on screen, long notes wrap, signature cards fit their text.
- [x] **Click through every new page (Dec 18, 2026).** Done in a real Chrome driven by a script, on a copy of the database, signed in as each role:
  - [x] Student: My OJT (all 5 tabs), My clearance
  - [x] Academic Head: OJT monitoring, OJT hours & subjects, Clearance requests, Signing queue, Clearance status
  - [x] Cashier, Admission Officer, Registrar: Signing queue
  - [x] School Admin: Clearance setup, Signing queue (final approval), Clearance status (waive / reverse / revoke)
  - [x] Public: `/verify-clearance/<reference no.>` at phone width
- [ ] **A person tries it once**, using `SENGEN-OJT-and-Clearance-Test-Cases.md`, and scans a certificate's QR code with a phone.
- [ ] **Phone check on a real phone** (NFR-06): time in/out, journal photo upload, proof upload. _Layout at 360 px is done and a photo was uploaded on an Android emulator; a real phone has not been tried, and neither has an update of the student app on one._
- [x] **Apply the migrations** `OjtPlacementAgencyDetails` and `OjtMoaTemplate` to the dev database (done Dec 17, 2026; the live server applies them on its next start).
- [ ] **Set `Files:EncryptionKey` on the live server** (the publish script now stops on a placeholder or wrong-length key and warns if it is missing) before students upload medical certificates (see `deploy/deploymentplan.md` §3.6 S2 and §5). Without it, medical certificate uploads are refused. Back the key up with the database.
- [ ] **Publish the site** (the last package, `deploy/publish.zip`, is from Dec 15, before both subsystems), so the student app has a server with these pages and its release to download. Back up the app signing key first (`student-app/README.md`).
- [x] **Commit and push** every pass to `version-2.0` on GitHub (Dec 19, 2026).

### B. Confirm with the school (decisions made on their behalf)

- [ ] ITP required hours = **320** (BR-O2 says "to be confirmed"). HRS and HRA are still unset.
- [ ] The **checks each signatory makes** before signing (the spec marks them "proposed").
- [ ] The **names on the papers** (School Administrator, Academic Head, Program Heads, contact number and email): enter them under OJT hours & subjects. Until then they print as blank lines.
- [ ] The **MOA wording**: now STI's own paper. It calls every company "a corporation", so check it for government offices such as a city hall (OJT-11).
- [x] Whether an **unfinished OJT or clearance carries over**: OJT is taken once, so an unfinished one continues in the next term with its hours. An unfinished clearance blocks the next term (eighth pass).
- [x] Whether the school accepts an **agency's own MOA**: yes, after it accepts the agency's terms; then the agency and the school sign it.
- [x] How long **uploaded papers are kept**: until they are finished, backed up and downloaded (eighth pass).
- [ ] **Where the downloaded ZIPs are kept**, who may open them and for how long. Once the files are removed, the ZIP is the only copy.
- [ ] Whether **night shifts, rest days and holidays** count. The build accepts them: a night shift's hours go to the day it started, up to the daily limit.
- [ ] Whether there is more than one **clearance type** (e.g. graduation vs. semester). Both ways now work; add a type under Clearance setup only if the school uses one.
- [ ] Whether to switch on **idle sign-out** (NFR-09 asks for 15 minutes). It is built but off, because it applies to all of SEN-GEN, not only OJT and clearance.

- [x] Whether an **unfinished OJT holds the clearance**: no (Dec 19, 2026). It shows as a note with the hours left, to the student and to the Academic Head and School Admin. Graduating students can still be held by hand: hold the signature or post a deficiency.
- [ ] What an **OJT Coordinator** may do (tenth pass, above), and whether they should also open medical certificates. As built, they see only that one is on file.
- [ ] Whether **approved hours count after a termination for misconduct**. As built, approved hours always count.
- [ ] Whether a **promissory note clears the Cashier's item**. As built, it does.
- [ ] Whether the **MOA must be notarized before the student starts**, and whether **one MOA may cover several students** at one agency. The paper has the notary block, but the system only checks for a signed copy, and makes one MOA per student.
- [ ] How long to keep **resumes, and medical certificates** left out of the backups. These are not removed automatically.

### C. Requirements not built yet

| Priority | ID | What is missing |
| --- | --- | --- |
| — | — | Every OJT, clearance, shared and integration requirement is built (checked against the specification again on Dec 19, 2026). What remains is in A, B, D and E. |

### Done in the thirteenth pass (Dec 24, 2026)

- [x] **OJT: quick notes**, built apart from the clearance's. Above every remark box of OJT monitoring (return or reopen a day, return agency details, return the agency's terms or MOA, cancel an MOA, decline an end request, terminate) buttons fill in a remark with one click.
  - Ready-made remarks in `features/ojt/ojtNoteTexts.js`; saved ones (`OjtNoteTemplates`) are shared by the Academic Head and every OJT Coordinator, one title per box; a coordinator deletes only their own.
  - Remarks returned to two or more students in 180 days (duty days, agency details) are offered without saving. They name no student, so coordinators see them for every program.

### Done in the twelfth pass (Dec 24, 2026)

- [x] **Clearance: quick notes** (user's request; extends CLR-30). Buttons above every staff text box fill in a note with one click, with the office's name and the deficiency filled in; several can be combined, and the text can still be changed.
  - Ready-made notes for each office kind (Cashier, Admission, Registrar, Academic Head, School Admin, and any office), for holds, deficiencies (category, details and how to settle together), returned proof and settled remarks.
  - Ready-made reasons for the boxes of no office: declining a request, waiving, reversing, revoking and allowing enrollment.
  - "Save as a quick note" under the office boxes; saved notes now say which box they are for (older ones stay hold messages).
  - The office is also offered what it wrote for two or more students in the last 180 days. Text written for one student only is never offered.

### Done in the eleventh pass (Dec 23, 2026)

Each subsystem improved on its own; neither depends on the other.

- [x] **OJT: estimated finish.** From the hours of the last four weeks (approved days, and days not yet decided on the current agency) divided by the working days in them, the system estimates the finish date. Students see it on My OJT; the Academic Head and coordinators see it on the student and as the flag "At this pace, finishes after the term" (only when "Too few days left" does not already apply). No estimate in the first working week, before the start date, or after four idle weeks.
- [x] **Clearance: where and when.** Each office has an optional location and office hours (Clearance setup → Edit). My clearance shows them on every step not yet signed (NFR-05).

### Done in the tenth pass (Dec 19, 2026)

- [x] **OJT Coordinator**: under OJT hours & subjects, the Academic Head assigns faculty members to one or more programs, and can end it at any time. Several may share a program.
  - A coordinator gets OJT monitoring for those programs only: attendance, duty days, journals, agency details, duty hours, the report and the printed papers.
  - These stay with the Academic Head: the MOA and the agency's terms, marking ready, terminating, completing and grading, OJT setup, file backups, medical certificates and termination papers.
  - Students see who their coordinator is. Assignments and every review are in the audit trail under the coordinator's own name.
- [x] The agency's contact person is now labeled **Agency coordinator**, so the two are not confused.

### Done in the ninth pass (Dec 19, 2026)

- [x] INT-05 — **An unfinished OJT is a note, not a hold.** Holds it had already posted are lifted by the database update; the student's list keeps them as settled.
- [x] **Role access** (School Admin, Super Admin): a page of checkboxes that sets which functions each role has. It covers all of SEN-GEN. The server refuses a function that is turned off, and every change is in the audit trail.
  - Cannot be given away: the Super Admin's functions, a student's own pages, and OJT monitoring, OJT hours & subjects and File backups (they open medical certificates). Students never get an office function.

### Done in the eighth pass (Dec 19, 2026)

- [x] BR-C7 — **An unfinished clearance blocks the next term**: term activation, its approval, pre-authorization and enlistment are refused, and the message names the clearance and the next office. Never requesting a clearance also counts, if the student was enrolled that term and it had a clearance period; it can be requested late. Terms without a clearance period block no one.
- [x] **Academic Head override**: Clearance requests → Cannot enroll yet lists the students blocked. The Academic Head allows one or several for this term only, with a reason, and can withdraw it. The student is told and it is in the audit trail. The clearance stays open.
- [x] OJT-11 — **The agency's terms come first**: the student or the Academic Head uploads the agency's terms, the school accepts or returns them, and only then can the MOA signed by the agency and the school be uploaded.
- [x] **File backups** (Academic Head): every day, week or month the system gathers finished files into a ZIP with a folder for each term, program, section and student, files named after the student, and an Excel index. After a complete download, the files are removed from the system (7 days later by default; 0 to 90, or only by hand). Records stay, and a search tells which ZIP holds a file. Files that someone still has to act on are never taken.
- [x] **OJT is taken once**: a student who enrolls in the OJT subject again continues the same OJT, with its agency and hours, instead of starting an empty one. A completed OJT is never opened a second time.
- [x] OJT-40 — **One agency card for the student** in place of the list of agencies. The Academic Head still sees the full history.

### Done in the seventh pass (Dec 19, 2026)

- [x] OJT-11, OJT-13 — **The agency's own MOA**: when an agency will not use the school's MOA, its signed paper is scanned and uploaded instead. The Academic Head uploads it and it is recorded as signed; or the student uploads it and the Academic Head accepts or returns it with a remark. It can be one PDF or a photo of every page, joined in order (up to 20 pages, 15 MB). It also works after the school's MOA was generated, which is then not used.
- [x] OJT-13 — The scan of the school's signed MOA can also be several photos.
- [x] BR-C7 — **Unfinished clearances stay open in the next term.** Before, they disappeared from the student's page, the queues and the Academic Head's requests as soon as the next term became active. They now show with the name of their term, and queues go by the time of the request.
- [x] **Unfinished OJTs stay open in the next term** for the student and the Academic Head, marked "Carried over". Before, nobody could open them. OJT monitoring has a term picker, and finished students can still read and print their records.
- [x] **Dashboard cards** for both subsystems: each role sees its own work, and the student sees the next step.
- [x] **Help page**: the steps of the OJT and the clearance, the Cashier's role, and common questions.
- [x] NFR-11 — **Access log by date and student**: the Audit trail has From and To dates, finds a student by number, and exports to Excel. Viewing a medical certificate now records whose it is.
- [x] The Super Admin's dashboard showed the student's page; it now shows the staff dashboard.

### Done in the sixth pass (Dec 18, 2026)

- [x] CLR-02, BR-C7, NFR-12 — **Clearance types**: the School Admin can add another clearance (for example, for graduating students) with its own dates and offices. A student has one per type and term. Queue numbers stay in one line per office. With a single type, the pages look as before.
- [x] NFR-09 — **Idle sign-out**, set in minutes for staff and for students under System parameters (Super Admin). Off until it is set. It asks one minute before, and work in one tab keeps the others signed in. It is done by the pages: the sign-in itself still lasts 8 hours on the server.
- [x] **"What is still missing" lists** on Clearance setup and OJT hours & subjects: an office with no one to sign today, dates not set, no OJT subject, hours not set, names missing on the papers. The Academic Head also sees unstaffed offices on Clearance requests.

### Done in the fifth pass (Dec 18, 2026)

- [x] SH-05 — **Before and after values** in the audit trail, in their own fields (migration `AuditOldAndNewValues`).
- [x] NFR-02 — **Load test**: 200 simulated users, 207 OJT students, 6,291 duty days. The student list, the report and the reminders read every journal's text and hung under load; they now read only what they show.
- [x] CLR-25 — **Two signatories pressing at the same moment** could both get the same student. Now one gets the student and the other is told so.
- [x] CLR-02 — **A new office could not be added** with the order the form suggested, because the School Admin must sign last. It now goes right before the School Admin, and later offices move back by one.
- [x] OJT-17 — A time out within a minute of the time in now explains to use Undo.
- [x] NFR-01 — **Test case for every Must requirement**: `SENGEN-OJT-and-Clearance-Test-Cases.md`.

### Done in the fourth pass (Dec 18, 2026)

- [x] OJT-07 — **Resume on the school's form** (8.5 x 14 in): picture, schooling, awards, certifications, personal data, references and certification. Religion, weight and height are optional.
- [x] OJT-11 — **STI's MOA** is the built-in wording, with its signature and notary blocks. MOAs already issued keep their old wording and names.
- [x] OJT-14 — **Parent or guardian consent form** (FT-CRD-131-00), filled in, for the student and the Academic Head.
- [x] **Endorsement letter** (FT-CRD-135-01) for the Academic Head, once the student has sent the agency's details.

### Done in the third pass (Dec 18, 2026)

- [x] OJT-17/18 — **Night shifts**: a shift that passes midnight can be timed out, undone, typed in or corrected the next morning, up to 12 hours after it started. Before, it was treated as a forgotten time out. Screens and the DTR show "(next day)".
- [x] INT-03 — **Duty schedule and class overlaps**: the student enters weekly duty hours; they are accepted when the Academic Head marks the placement ready, and only the Academic Head changes them after that. A class in those hours is flagged when the student requests it (they must confirm), in the Registrar's approvals, on My OJT and in OJT monitoring. It never blocks, and the OJT subject's own class is ignored.
- [x] SH-04 — **OJT reminders** (hourly check, in-app and email): a forgotten time out, once; days not sent for review after 3 days, at most weekly; the Academic Head's items waiting 3 days or more, at most weekly.
- [x] OJT-18 — Time still open when a placement is terminated is now kept in the day's time history.
- [x] OJT-24, CLR-05 — Photos are made smaller before upload (OJT files and clearance proofs).
- [x] **Student app** for Android (`student-app/`, `app-releases/`) with update notices.
- [x] NFR-03, NFR-10, NFR-12 — checked by automated tests (see E).

### Done in the second pass

- [x] SH-04 / CLR-11 — **Deadline reminders** (hourly, each sent once): students with unsigned items 3 days, 1 day and on the closing day; each office's signatories with the number waiting; the Academic Head with undecided requests; the School Admin the day after closing with the list not completed; students the day before a deficiency's due date.
- [x] CLR-06 — **Import deficiencies from Excel** on the Signing queue → Deficiencies tab: template download, "Check file" preview with every rejected row and its reason, then import.
- [x] SH-08 — **Clearance status exports to Excel** (clearances + a summary sheet).
- [x] INT-06 — **Clearance status shows earlier terms** (term picker), so last term stays visible after the next term starts.
- [x] NFR-11 — **Medical certificates encrypted at rest** (AES-256-GCM, key `Files:EncryptionKey`); each view still logged.
- [x] INT-04 — **Completing an OJT records the internship subject as Passed** in the academic record, with the final grade in the remarks. A verdict the Registrar already recorded is left alone. (The record holds verdicts, not grades.)
- [x] CLR-31 — The final-approval summary shows each signing **date** and any **waive reason**.
- [x] OJT-11 — **The school's MOA wording**: the Academic Head edits it on OJT setup (fields such as `{StudentName}` filled in, preview PDF, restore built-in text). An MOA keeps the wording it was generated with.
- [x] NFR-14 — The student's clearance page **refreshes the queue position** every 20 s while waiting.

### D. Small gaps to tidy

- [ ] BR-O3 (BSIT 486-hour minimum) is coded but unreachable: SEN-GEN has no BSIT program track. Revisit if BSIT is added.
- [x] SH-05: separate old-value and new-value fields, shown as Before and After on the Audit trail.
- [ ] Sign-in limit: one internet address may try 20 sign-ins a minute. A computer lab signing in together on a clearance day could reach it. Decide whether to raise it for the school's address.
- [ ] Student app: its photo picker returns one photo at a time, so pages of an MOA are added one by one. Picking several at once needs a new release of the app.
- [x] Test data: `dev-data/ojt-clearance-seed.sql` fills OJT and clearance for students already registered in the development database; `dev-data/ojt-clearance-remove.sql` undoes it. The seed marks IT103 as the OJT subject and keeps the clearance open until Jan 8, 2027.

### E. Testing and release (NFRs — no code, but must be done)

- [x] NFR-01 Black-box test case for every Must requirement. _Every Must requirement has one; 80 cases, all passed._
- [x] NFR-02 Load test: 95% of pages within 3 s with 200 users. _95% within 0.53 s, slowest 2.91 s, no errors, on the development PC; not measured on the live host._
- [x] NFR-03 Approve 200 clearance requests in one action within 10 s. _Automated test: 1.3 s on the development PC; not measured on the live host._
- [~] NFR-04 Latest two versions of Chrome, Edge, Firefox, Safari. _Chrome and Edge (Dec 24, 2026): every sidebar page of every role opens with no errors and passes the accessibility check, and six dialogs pass the keyboard check, in Edge as in Chrome. Firefox and Safari are not on the test PC and still need a person to try them, Safari on an iPhone or a Mac._
- [ ] NFR-05 First-time student finds the holding office within 1 minute (9 of 10 trials).
- [ ] NFR-07 99% availability during clearance periods.
- [ ] NFR-08 Daily backups restore within 4 hours (drill each term).
- [x] NFR-10 Access-control test: changing an ID in a URL never opens someone else's record. _Automated tests: all OJT and clearance addresses refuse visitors, staff addresses refuse students, and another student's IDs open and change nothing._
- [x] NFR-12 Add an office or clearance type and change required hours without code changes. _Automated test._
- [ ] NFR-13 Clean install from written steps within 2 hours.
- [ ] NFR-14 Hold note emailed within 2 minutes (outbox checks every 30 s — confirm with real SMTP). Queue positions now refresh every 20 s on both sides.

---

## 2. Full status by requirement

### Shared

| Status | ID | Requirement | Note |
| --- | --- | --- | --- |
| [x] | SH-01 | Sign in with existing SEN-GEN account | New Cashier role added |
| [x] | SH-02 | Limit users to their role, office and program | Server-side role checks; signatories limited to assigned offices |
| [x] | SH-03 | OJT Monitoring only for Academic Head and OJT-enrolled students | Also the Super Admin, by request (Dec 17, 2026). School Admin still hidden |
| [x] | SH-04 | Notify in-app and by email on status change / near deadline | Closing-date, due-date and OJT reminders |
| [x] | SH-05 | Uneditable log with user, time, old and new value | Before and After fields; journals and MOA text are left out |
| [x] | SH-06 | PDF/JPG/PNG only, size limit | 5 MB; checks the file's real type |
| [x] | SH-07 | Admin changes terms, offices, accounts without code | |
| [x] | SH-08 | Export reports to PDF and Excel | OJT report and clearance status (Excel); journal/DTR/MOA/resume/certificate PDFs |

### OJT Monitoring

| Status | ID | Requirement | Note |
| --- | --- | --- | --- |
| [x] | OJT-01 | Required hours per program and term | OJT hours & subjects page |
| [x] | OJT-02 | Daily hour limit | |
| [x] | OJT-03 | No OJT start until hours are set | Mark-ready refuses |
| [x] | OJT-04 | Ask whether a change applies to students already on OJT | Checkbox on save |
| [x] | OJT-05 | List OJT-enrolled students from SEN-GEN | Subjects flagged as OJT |
| [x] | OJT-06 | Resume with SIS data filled in | |
| [x] | OJT-07 | Resume PDF from the school's template | STI's resume form |
| [x] | OJT-08 | Update and regenerate resume | |
| [x] | OJT-09 | Student enters establishment details | Kept per student (security fix). "Supervisor" is shown as "Coordinator"; their name and phone number are optional |
| [x] | OJT-10 | Academic Head confirms or returns | |
| [x] | OJT-11 | Only Academic Head generates MOA from template | An agency's own MOA can be uploaded instead. STI's MOA, editable on OJT setup; each MOA keeps the wording it was generated with |
| [x] | OJT-12 | MOA generated / released / signed status | |
| [x] | OJT-13 | Upload signed MOA scan | One PDF, or a photo of each page |
| [x] | OJT-14 | Medical certificate and parental consent, show missing | Consent form prints filled in |
| [x] | OJT-15 | Mark ready with start date after MOA signed | |
| [x] | OJT-16 | Time in disabled until ready and start date | |
| [x] | OJT-17 | Time in/out with breaks, server clock | Night shifts may pass midnight. Asks before recording; a wrong click can be undone for 5 minutes; a double click starts only one session |
| [x] | OJT-18 | Manual time with reason, marked manual | Recorded times can be corrected or removed with a reason until the day is sent; the original stays in the day's time history |
| [x] | OJT-19 | Daily hours and running total | |
| [x] | OJT-20 | Reject overlaps / future times, cap at daily limit | |
| [x] | OJT-21 | Printable monthly DTR | |
| [x] | OJT-22 | Upload photo of signed DTR | |
| [x] | OJT-23 | One journal entry per duty day | |
| [x] | OJT-24 | Images with captions, up to a limit | 5 per day |
| [x] | OJT-25 | Draft and edit until approved | |
| [x] | OJT-26 | Open day's DTR + journal + images; approve or return | |
| [x] | OJT-27 | Approve several days at once | |
| [x] | OJT-28 | Hours per student, filter by program and section | |
| [x] | OJT-29 | Student sees own hours | |
| [x] | OJT-30 | Flag idle students / too few days left | Daily attendance view: on duty, not timed in, timed out, and records to check (no time out, under 15 minutes, changed times) |
| [x] | OJT-31 | Upload HTE evaluation and certificate of completion | |
| [x] | OJT-32 | Mark Completed when hours are met | |
| [x] | OJT-33 | Report: MOA status, hours, completion | Excel |
| [x] | OJT-34 | Full journal with images as one PDF | |
| [x] | OJT-35 | Terminate a placement | |
| [x] | OJT-36 | Student requests termination | |
| [x] | OJT-37 | Time in disabled on termination; pending days stay reviewable | |
| [x] | OJT-38 | Remaining hours across all agencies | |
| [x] | OJT-39 | New agency repeats OJT-10..16 | |
| [x] | OJT-40 | Every agency with dates, hours, MOA, termination reason | Academic Head only. By request (Dec 19, 2026) the student sees one card: the agency where they take their OJT |
| [x] | OJT-41 | Terminations by agency, program, reason | Second sheet of the Excel report |

### OJT business rules

| Status | ID | Note |
| --- | --- | --- |
| [x] | BR-O1 | Hours stored per program/term, never in code |
| [~] | BR-O2 | ITP seeded at 320 — **confirm with school** |
| n/a | BR-O3 | No BSIT program track in SEN-GEN |
| [x] | BR-O4 | Student cannot generate or download the MOA |
| [x] | BR-O5 | |
| [x] | BR-O6 | |
| [x] | BR-O7 | Details lock on MOA; cancel to correct |
| [x] | BR-O8 | Needs complete DTR + journal |
| [x] | BR-O9 | Reopen with reason |
| [x] | BR-O10 | One active agency; hours carry over |
| [x] | BR-O11 | Images: student + Academic Head only; consent checkbox |
| [x] | BR-O12 | Read-only after completion |
| [x] | BR-O13 | |
| [x] | BR-O14 | |
| [x] | BR-O15 | MOA marked Terminated |

### Student Clearance

| Status | ID | Requirement | Note |
| --- | --- | --- | --- |
| [x] | CLR-01 | One period per semester, closes by semester end | |
| [x] | CLR-02 | Assign signatories; adjust list/order for new signatory or clearance type | Offices, order and clearance types |
| [x] | CLR-03 | Request while period is open | |
| [x] | CLR-04 | Post deficiency with type, details, amount, due date, how to settle | |
| [x] | CLR-05 | Student uploads proof; office accepts or returns | |
| [x] | CLR-06 | Import deficiencies from Excel | Preview with rejected rows and reasons |
| [x] | CLR-07 | Check, then sign or hold with note | |
| [x] | CLR-08 | Sign several at once | |
| [x] | CLR-09 | Substitute signatory for a date range | |
| [x] | CLR-10 | Student sees each office, hold reason, next step | |
| [x] | CLR-11 | Reminders near closing; remaining list to School Admin | Hourly sweep, each reminder once |
| [x] | CLR-12 | Fully Cleared button only when ready | |
| [x] | CLR-13 | Certificate with reference number and QR code | |
| [x] | CLR-14 | Public check page | Own rate limit |
| [x] | CLR-15 | Revoke certificate | |
| [x] | CLR-16 | Promissory note | Cashier only |
| [x] | CLR-17 | Pending by office, average days, common deficiencies | On Clearance status page |
| [x] | CLR-18 | Approve/decline requests, one or several | |
| [x] | CLR-19 | Functions open only after approval | |
| [x] | CLR-20 | One signatory at a time, in order | |
| [x] | CLR-21 | Request again after settling | |
| [x] | CLR-22 | Queue per signatory with queue number | |
| [x] | CLR-23 | Any office can post deficiencies early | |
| [x] | CLR-24 | Queue number, number ahead, status | |
| [x] | CLR-25 | Open next and lock | Holds even when two press together |
| [x] | CLR-26 | Note required on hold | Hold also creates a deficiency (BR-C3) |
| [x] | CLR-27 | Email the note; show it on the page | |
| [x] | CLR-28 | Held student leaves queue; rejoins at the end | |
| [x] | CLR-29 | Retry failed emails; show undelivered | Outbox retries; status shown in "Recently done" |
| [x] | CLR-30 | Saved notes | |
| [x] | CLR-31 | Summary beside Fully Cleared | Names, signing dates, waive reasons |
| [x] | CLR-32 | Fully Cleared → certificate + email | |

### Clearance business rules

| Status | ID | Note |
| --- | --- | --- |
| [x] | BR-C1 | Nothing in SEN-GEN blocks exams on clearance |
| [x] | BR-C2 | Promissory note supported |
| [x] | BR-C3 | Hold needs an open deficiency (auto-created) |
| [x] | BR-C4 | Assigned office only; never own clearance |
| [x] | BR-C5 | Only School Admin waives, with reason |
| [x] | BR-C6 | Reverse with reason until final approval; later signatures removed |
| [x] | BR-C7 | One per type and term; late flag |
| [x] | BR-C8 | Five offices seeded |
| [x] | BR-C9 | Fixed order; School Admin last |
| [x] | BR-C10 | |
| [x] | BR-C11 | |
| [x] | BR-C12 | |
| [x] | BR-C13 | |
| [x] | BR-C14 | |
| [x] | BR-C15 | |

### Integration

| Status | ID | Requirement | Note |
| --- | --- | --- | --- |
| [x] | INT-01 | Read student/program/section/term/enrollment without duplicating | |
| [x] | INT-02 | Students in an internship subject are eligible | `IsInternship` flag on subjects |
| [x] | INT-03 | OJT duty times → scheduler | Weekly duty schedule on the placement, with overlap warnings. The generator plans blocks before students enlist, so the times are checked against the student's classes instead of inside it |
| [x] | INT-04 | Final internship grade → academic record | Passed verdict + grade in remarks |
| [x] | INT-05 | Unfinished OJT shown as a note on the clearance; it holds nothing (changed Dec 19, 2026) | Tested |
| [x] | INT-06 | Clearance status for enrollment staff for the next term | Term picker on Clearance status |
| [x] | INT-07 | No OJT note without an OJT subject | Tested |

---

## 3. Summary

| Area | Done | Partly | Not started | n/a |
| --- | --- | --- | --- | --- |
| Shared (SH) | 8 | 0 | 0 | 0 |
| OJT requirements | 41 | 0 | 0 | 0 |
| OJT business rules | 13 | 1 | 0 | 1 |
| Clearance requirements | 32 | 0 | 0 | 0 |
| Clearance business rules | 15 | 0 | 0 | 0 |
| Integration | 7 | 0 | 0 | 0 |
| NFRs | NFR-01, NFR-02, NFR-03, NFR-10, NFR-11 and NFR-12 done; NFR-09 built but switched off (see §1B); the rest are tests and release work (see §1E) | — | — | — |
