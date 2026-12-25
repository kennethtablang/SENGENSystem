# SEN-GEN OJT Monitoring & Student Clearance — Black-box Test Cases (NFR-01)

One test case for every **Must** requirement in `SENGEN-OJT-and-Clearance-Requirements.md`. Each can be repeated by
hand from the steps alone.

**How it was checked:** **A** = automated test against a real SQL Server database (`dotnet test`).
**B** = clicked through in a real browser (Chrome, driven by a script with real mouse and keyboard input) on a copy of
the development database, signed in as that role.

_Last run: December 24, 2026. 86 cases, all passed. 541 automated tests pass. A person has not yet repeated them by hand._

## Shared

| ID | Steps | Expected result | Checked | Result |
| --- | --- | --- | --- | --- |
| SH-01 | Sign in with an existing student, Cashier, Admission, Registrar, Academic Head and School Admin account. | Each opens SEN-GEN with no new account. | A, B | Passed |
| SH-02 | Signed in as the Registrar, open the Cashier's queue. As a student, open a staff address and another student's ID. | All refused; nothing is shown or changed. | A | Passed |
| SH-03 | Open My OJT as a student with an OJT subject, and as one without. | The entry shows only for the first. | A, B | Passed |
| SH-04 | Place a hold; let a closing date and a due date come near. | An in-app notice and one email in the outbox for each. | A | Passed |
| SH-05 | Approve, sign, waive and reverse, then open the Audit trail as School Admin. | Each entry shows the user, the time, and the values before and after. It has no edit or delete button. | A, B | Passed |
| SH-06 | Upload a PDF, a text file, and a program renamed to `.pdf`. | Only the real PDF is accepted. | A, B | Passed |
| SH-07 | Add a clearance office; change a program's hours. | Both take effect at once, with no new release. | A, B | Passed |

## OJT Monitoring

| ID | Steps | Expected result | Checked | Result |
| --- | --- | --- | --- | --- |
| OJT-01 | Academic Head: OJT hours & subjects → set 300 hours for HRS → Save. | "Saved. HRS requires 300 hours." | A, B | Passed |
| OJT-02 | Set "Most hours a day" to 8; approve a 9-hour day. | 8 hours are counted. | A, B | Passed |
| OJT-03 | With no hours set for the program, mark a student ready. Set the hours and try again. | Refused first, then allowed. | A | Passed |
| OJT-05 | Flag a subject as OJT and open OJT monitoring. | Its enrolled students are listed. | A, B | Passed |
| OJT-06 | Student: open Resume. | Name, program and contact details are already filled in. | A, B | Passed |
| OJT-07 | Save the resume and download it. | A PDF on the school's form. | A, B | Passed |
| OJT-09 | Student: enter the agency's details, with no coordinator, and send. Try an empty form. | Accepted without a coordinator; the empty form is refused with a reason. | A, B | Passed |
| OJT-10 | Academic Head: return the details with a remark, then confirm them when sent again. | The student sees the remark; then "Confirmed". | A, B | Passed |
| OJT-11 | Academic Head: generate the MOA. Look for it as the student. | A filled-in PDF for the Academic Head; the student cannot generate or download it. | A, B | Passed |
| OJT-12 | Record the MOA as released, then signed. | The student sees each status. | A, B | Passed |
| OJT-13 (a) | Student: My OJT → Agency & MOA → Upload the agency's MOA, with two photos. Academic Head: return it with a remark; accept it when sent again. | One PDF of two pages. The student sees the remark; then "MOA accepted". The school's MOA number is gone. | A, B | Passed |
| OJT-13 (b) | Academic Head: Use the agency's MOA… on a confirmed agency. | Recorded as signed at once. | A | Passed |
| OJT-15 | Mark a student ready before and after the MOA is signed. | Possible only after signing, with a start date. | A, B | Passed |
| OJT-16 | Student: time in before being marked ready. | Refused. | A | Passed |
| OJT-17 | Time in, time out. Time in twice. Undo a wrong click. | Server time is used; one session only; undo works for 5 minutes. | A, B | Passed |
| OJT-18 | Enter a missed time with a reason. | Saved and marked "Manual" for the Academic Head. | A, B | Passed |
| OJT-19 | Add sessions on several days. | Daily hours and the running total match. | A, B | Passed |
| OJT-20 | Enter overlapping times, a future time, and a day before the start date. | All refused with the reason. | A, B | Passed |
| OJT-23 | Open a day; write activities and a reflection; save. | One entry is kept for that day. | A, B | Passed |
| OJT-24 | Attach a photo with a caption to the entry. | Shown to the student and the Academic Head only. A sixth photo in a day is refused. | A, B | Passed |
| OJT-25 | Save a draft, edit it, send the day, edit again. | Editable until sent; locked after; open again when returned. | A, B | Passed |
| OJT-26 | Academic Head: open a day; return it with a remark; approve it later. | Times, journal and photos are together; the student sees the remark. | A, B | Passed |
| OJT-28 | Filter and search the student list. | Required, approved, waiting and remaining hours for each student. | A, B | Passed |
| OJT-29 | Student: open the Overview. | The same four figures for themselves. | A, B | Passed |
| OJT-32 | Mark a student Completed below and at the required hours. | Refused below; allowed at the requirement. | A, B | Passed |
| OJT-33 | Download the report. | An Excel file with MOA status, hours and completion. | A, B | Passed |
| OJT-35 | Terminate a placement with a reason, last duty date, details and a file. | The placement is closed and the file is kept. | A, B | Passed |
| OJT-37 | After a termination, open the DTR. | No time in; earlier days can still be reviewed. | A, B | Passed |
| OJT-38 | Check the hours after a termination. | Approved hours from the first agency still count. | A, B | Passed |
| OJT-39 | Student: enter the next agency. | The same steps start again before time in opens. | A, B | Passed |
| OJT-40 | Open a student who changed agencies, as the Academic Head and as the student. | The Academic Head sees every agency with dates, hours, MOA status and the reason it ended. The student sees one card with the current agency. | A, B | Passed |

## Student Clearance

| ID | Steps | Expected result | Checked | Result |
| --- | --- | --- | --- | --- |
| CLR-01 | School Admin: set a closing date after the term ends, then one inside it. | The first is refused; the second is saved. | B | Passed |
| CLR-02 | Add an office before the School Admin, assign a signatory, remove them, rename the office. Add a clearance type with fewer offices and its own dates; request both. | The School Admin still signs last. Each clearance lists only its own offices and has its own certificate. | A, B | Passed |
| CLR-03 | Request a clearance before, during and after the period. | Possible only while it is open. | A, B | Passed |
| CLR-04 | Cashier: post a deficiency with type, amount, due date and how to settle it. | The student sees all of it. | A, B | Passed |
| CLR-05 | Student uploads proof; the office returns it, then accepts a new one. | The student sees why it was returned; then "Settled". | A, B | Passed |
| CLR-07 | Open a waiting student; sign, or hold with a note. | The student sees the result. | A, B | Passed |
| CLR-08 | Tick waiting students and sign them together. | Signed; those with an open deficiency are skipped and named. | A, B | Passed |
| CLR-10 | Student: open My clearance during a hold. | Each office's status, the reason and the next step. | A, B | Passed |
| CLR-12 | School Admin: open final approval before and after the other offices sign. | Possible only when all four are signed or waived and nothing is open. | A, B | Passed |
| CLR-13 | Student: download the certificate. | A PDF with a reference number and a QR code. | A, B | Passed |
| CLR-14 | Open the check page signed out, with a real and a made-up number. | "Valid" with the issue date only; the made-up one is not found. | A, B | Passed |
| CLR-15 | Revoke the certificate with a reason and check it again. | "Not valid". | A, B | Passed |
| CLR-16 | Cashier: record a promissory note with a due date. | The deficiency shows "Promissory note" and no longer blocks signing. | B | Passed |
| CLR-18 | Academic Head: decline one request with a remark; approve several together. | The student sees the remark; the rest open. | A, B | Passed |
| CLR-19 | Student: open My clearance before approval. | No signing buttons. | A, B | Passed |
| CLR-20 | Ask the second office to sign before the first has signed. | Refused. | A, B | Passed |
| CLR-21 | Settle the deficiency and ask the same office again. | Back in its queue. | A, B | Passed |
| CLR-22 | Several students ask the same office. | Each gets the next queue number. | A, B | Passed |
| CLR-24 | Student: look at the page while waiting. | Queue number, how many are ahead, and the status. | A, B | Passed |
| CLR-25 | A signatory and a substitute open or sign the same student at the same moment. | One gets the student; the other is told so. | A | Passed |
| CLR-26 | Hold with an empty note, then with a note and a date. | The empty one is refused. | A, B | Passed |
| CLR-27 | Save a hold. | The note is on the student's page and its email is in the outbox. _Arrival in a real inbox is NFR-14._ | A, B | Passed |
| CLR-28 | Hold a student, then let them ask again. | Out of the queue; then at the end with a new number. | A, B | Passed |
| CLR-31 | School Admin: open final approval. | Every signatory's name and date, and any waived item. | A, B | Passed |
| CLR-32 | Press Fully Cleared and confirm. | Status "Fully Cleared", a certificate, and an email in the outbox. | A, B | Passed |

## Integration

| ID | Steps | Expected result | Checked | Result |
| --- | --- | --- | --- | --- |
| INT-01 | Compare a student's details in OJT and clearance with Registration. | The same record, not a copy. | A, B | Passed |
| INT-02 | Approve a student's place in an OJT subject. | The student appears in OJT monitoring. | A, B | Passed |
| INT-05 | Ask every office to sign with the OJT unfinished. | All can sign and the student becomes Fully Cleared. The student, the Academic Head and the School Admin see the hours left. | A, B | Passed |
| INT-06 | Enrollment staff: open Clearance status and choose a term. | Status and open deficiencies for that term. | A, B | Passed |
| INT-06 (a) | Activate the next term while a student's OJT and clearance are unfinished. | Both stay open to the student and the offices, with the name of their term. | A, B | Passed |
| INT-07 | Clear a student with no OJT subject. | No OJT note. | A | Passed |

## Added by the school's request (Dec 19, 2026)

| ID | Steps | Expected result | Checked | Result |
| --- | --- | --- | --- | --- |
| ADD-01 | Leave a clearance unfinished, make the next term active, then try to activate, pre-authorize and enlist that student. | Each is refused and names the unfinished clearance. | A, B | Passed |
| ADD-02 | As the Academic Head, open Clearance requests → Cannot enroll yet, choose Allow… and give a reason. Then withdraw it. | The student can enroll for that term only; after the withdrawal the block is back. Other roles are refused. | A, B | Passed |
| ADD-03 | As a student, upload the agency's terms, then try to upload the signed MOA before the school accepts them. | The signed MOA is refused until the Academic Head accepts the terms. | A, B | Passed |
| ADD-04 | As the Academic Head, choose File backups → Back up now, then Download ZIP. | One folder per term, program, section and student; files carry the student's name; `Index.xlsx` lists them. | A, B | Passed |
| ADD-05 | Try to remove files before the ZIP is downloaded, or after an incomplete download. | Refused; every file is still in the system. | A | Passed |
| ADD-06 | Remove the files after a download, then open the student's journal and one of the files. | The record opens and says the photo is in the school's backup. The Academic Head sees which ZIP holds it. | A, B | Passed |
| ADD-07 | Enroll a student with an unfinished OJT in the OJT subject again next term. | The same OJT continues, with its agency and hours. After completion, enrolling again opens no second OJT. | A | Passed |
| ADD-08 | As the School Admin or Super Admin, open Role access, clear Enlistment approvals for the Registrar and save. | The Registrar no longer sees the page, and the server refuses it. Ticking it again brings it back. | A, B | Passed |
| ADD-09 | On Role access, tick Audit trail for the Cashier and save. | The Cashier can open the audit trail and nothing else new. The change is in the audit trail. | A, B | Passed |
| ADD-10 | As the Academic Head, open OJT hours & subjects → OJT Coordinators, add a faculty member and tick ITP. Sign in as them. | OJT monitoring appears and lists ITP students only. They can review days and agency details; the MOA, ready, terminate and complete buttons are absent and the server refuses them. | A, B | Passed |
| ADD-11 | Clear the tick while the coordinator is signed in. | The server refuses them at once and the page leaves their sidebar. | A, B | Passed |
| ADD-12 | As a student under way for a week or more, open My OJT. Then, as the Academic Head, open the same student on OJT monitoring. | Under the hours bar: the estimated finish and the pace it comes from. When it is after the term's end, the note is red and the list flags "At this pace, finishes after the term". | A, B | Passed |
| ADD-13 | As the School Admin, edit the Cashier office on Clearance setup: location "Ground floor, window 2", hours "Mon–Fri, 8:00 AM–5:00 PM". Open My clearance as a student. | The Cashier's step shows Where and Hours. Clearing both fields removes them. | A, B | Passed |
| ADD-14 | As the Cashier, open a student and choose Hold. Click "Unpaid balance", then "Come in person". | Both notes fill the message on separate lines, with "Cashier" written in. Nothing is typed. "Save as a quick note" keeps it for the office. | A, B | Passed |
| ADD-15 | As the Cashier, choose Post a deficiency and click "Other fees unpaid". Post the same deficiency for a second student, then open the Quick notes tab. | Category, details and how to settle fill in together. The tab lists it under "Written for 2 students", with Save. | A, B | Passed |
| ADD-16 | As the Academic Head, open a submitted duty day on OJT monitoring and click "Journal too short", then "Reflection missing". | Both remarks fill the box on separate lines. "Save as a quick note" keeps a typed remark, and it then shows first with a ×. | A, B | Passed |
| ADD-17 | As an OJT Coordinator, open Return agency details. Delete a quick note the Academic Head saved, then one of your own. | Their own is deleted; the Academic Head's is refused with a message. | A, B | Passed |
