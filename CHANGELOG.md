# Changelog

What changed in each version of SEN-GEN. The app shows this list under **Help & about > What's new**,
so write it for the people who use SEN-GEN, one line per change.

The sections are **Students**, **Staff**, **Fixes** and **For maintainers**. Students do not see
*Staff*, and nobody sees *For maintainers* or *Unreleased* in the app. Add each change under
*Unreleased* when you make it. `.\deploy\new-version.ps1` gives them a version number and a date.

| Number | When it goes up | Example |
|---|---|---|
| **Major** (3.0.0) | A new part of the system, or a change in how an office works | OJT monitoring and clearance |
| **Minor** (2.1.0) | A new function in a part that already exists | A new report |
| **Patch** (2.0.1) | Only fixes | A wrong total corrected |

The student Android app has its own number, because it is released separately (`app-releases/`).

## Unreleased

### Students

- The front page is live: it shows the current term with its enrollment stages, says whether new students can register and returning students can activate their term, and marks each of those ways in as open or closed. What to prepare comes from the Registrar's requirement list: pick new student or transferee and the program to see exactly the papers to bring, with the ones needed before choosing subjects marked.
- The Student Information Sheet and Term activation pages say so at the top when they are closed, before anything is filled in.
- The front page has a section on the Android app: following your enrollment, choosing subjects and seeing your class schedule from your phone, a picture of the app, and the download with its version and size. Android phones get a Get the Android app button under the headline, and a new question explains that the app is optional. iPhones aren't offered it.
- The app's download page (/get-app) is rebuilt in the front page's look: the download and a picture of the app at the top, then how to install in three steps, what to do without an Android phone, and what's new in each version. On a computer it shows the address to open on the phone.
- A fresher look across SEN-GEN: the top bar shows the term and where it is in enrollment as a short track, the sidebar's highlight slides to the page you open, pages settle in once instead of box by box, and labels and table headings are no longer in small capitals.
- An empty My schedule has a button to Subject enlistment, and the sign-in page reads more plainly.
- Choices slide: in Settings, OJT, Clearance and Notifications the highlight moves to the option you pick, and questions on the landing page and in Help & about open and close smoothly (both stay still with reduced motion). Statuses stay on one line on a phone, and grey statuses still show on shaded rows.
- A student who shifts to another course sees a "Get your credits evaluated" step, and their subjects carried over from the old course on My subjects.
- My subjects lists this term's subjects: back subjects, subjects to take again, and where each one stands.
- The official Student ID shows on Document requirements, My subjects and the dashboard once it is assigned.
- "Show every section" says which classes you cannot request (not one of your subjects, or you already hold a seat in that subject) instead of offering a button that is refused.
- **Recommended subjects:** Subject enlistment shows what to take this term from your curriculum, why, and one class for each that does not overlap the others. Enroll in all of them at once, or reserve seats one by one. This replaces the whole-block request.
- The page says if you are a regular or an irregular student. Transferees are irregular: their list follows the Registrar's credit evaluation and can mix blocks and years.
- A subject you cannot take yet says why before you ask for it.
- Long forms, such as the Student Information Sheet, ask before you leave with something not saved.
- The Help page now says how to set a new password yourself with "Forgot password?".
- Subject enlistment shows how many units you may take this term and how many you have. A subject that would put you over the limit says to ask the Registrar for an overload.
- **Owlie AI:** when the school turns it on, a round owl button at the bottom right of every page opens Owlie, a help assistant you can ask how to do things in SEN-GEN. It links to the page you need, can't see your records, and the conversation is kept only until you close the browser. Its answer appears as it is written, and a Stop button ends it early. Owlie knows how things stand at the school today, such as whether enlistment is open, the unit limit and the clearance period, and suggests questions that fit the page you are on.
- **Owlie AI points the way:** under each answer, Owlie shows a button for each page where you do the work. Click it to go there; on a phone Owlie closes so you can see the page.
- **Owlie AI and your privacy:** before your first question, Owlie explains what is sent to the AI service and what is not. Emails, phone numbers, ID numbers and passwords are taken out of your questions before they are sent, and Owlie shows when it did. Your name is no longer sent, and your chat is erased when you sign out.
- **When will my OJT be done?** My OJT shows the date you finish at your pace of the last four weeks, and warns you if that is after the term ends.
- **Where is the office?** My clearance shows where each office is and its office hours, once the school has entered them.

### Staff

- **Privacy Policy and Terms, version 3:** both now describe Owlie AI: what is sent to Anthropic, what is removed first, and that chats are not saved. Everyone is asked to agree again the next time they visit. Have the school's Data Protection Officer review the new text before Owlie is turned on.
- The dashboard's figures are one panel instead of eight boxes, lists keep names and dates on one line (without "GMT+8" on every row), and the schedule board shows short day names that fit.
- With **All rooms** chosen, the Schedule board's timetable takes twice the width and the hours tracker sits under it, so classes that share a time can be read. Buttons repeated on every row of a list are outlined and turn gold on the row you point at, a number that is still a registration number shows a small *Reg. no.* tag instead of a line of text, the student record's labels are no longer in capitals (the student's details still are), empty lists say what to do next, and the audit trail writes OJT and SIS in capitals and keeps each action on one line.
- Faculty load's filter sits beside the semester, above the list. The notice for a new registration reads "submitted an SIS registration for ITP" instead of "a ITP".
- OJT monitoring and Clearance status can be sorted by any column and are shown in pages.
- Rows that open a record can be reached with the Tab key and opened with Enter.
- **Shift course:** the Registrar can move a student to another course. Subjects they passed that the new course also has carry over, the rest is settled on Evaluate transferee, and the student enlists once that is done. Their old results stay on file.
- The Registrar can correct a student's program and student type under Edit details.
- Approving several of one student's seats at once sends that student one email listing them, not one email per subject.
- Evaluate transferee has a "Not completed" view, and the dashboard's "transferees to evaluate" opens it. The checklist adds the papers the new one asks for, and the student's subjects follow the new program.
- Lowering the seat cap lists the sections still above it, not just how many there are.
- Importing results again says which rows were already on file instead of calling them updated.
- Admission requirements can be put in order with ↑ and ↓ buttons. Each move is recorded in the audit trail.
- Revoke on Pre-authorization asks first, and says what the student loses.
- Confirming a registration emails the student that their SIS is confirmed.
- A registration on Registration (SIS) opens in a dialog in the middle of the screen instead of a panel sliding in from the side. It stays in place while the list behind it is still, and it asks before closing with a checklist change not saved.
- Pages open faster. The landing and sign-in pages download about a fifth less code, the SEN-GEN logo is a fifth of its old size with no visible change, the browser tab icon is 6 kB instead of 152 kB, and React is kept in a separate file the browser reuses after an update.
- More settings on the Settings page: typeface (IBM Plex Sans or the device's own font), line spacing, underlined links, rows per page for every table (on a new Tables tab, with the striped-rows and sticky-headers settings), a Ctrl+K or / shortcut to "Find a function", a soft chime for new notices, and desktop alerts for new notices while SEN-GEN is in a background tab.
- Dialogs now have a closing animation as well as an opening one, everywhere in the system. Settings → Behavior chooses the style (Pop, Slide, Fade or None) and the speed, with a Preview button.
- Pop-up notices have the SEN-GEN look in light and dark: the icon in a tinted circle as in the bell's list, a title and the message, the system's colours, and a glide in and fade out instead of the bounce. A new notice that arrives while SEN-GEN is open also shows as a pop-up that opens it when clicked (Settings → Notifications, on by default, with a Preview). The countdown bar can be turned off.
- OJT Monitoring and Student Clearance are no longer on the main dashboard. Each has its own overview at the top of its group in the sidebar (OJT overview, Clearance overview), with what is waiting for you there, its cards and its pages. The Cashier's dashboard is the Clearance overview.
- **Student clearance progress:** on Clearance status, search a student's name and open their row to see what they still have to do, in order (offices left to sign, holds to settle, deficiencies with due dates), each office's step with who signed or held it and the hold note, and every deficiency an office posted with how to settle it, the student's note and the office's remarks. For the Academic Head, School Admin, Super Admin and the signatory offices.
- **Preview PDF** on the MOA wording opens the sample MOA in a dialog to check before downloading. Nothing is saved until you press Download PDF.
- A Faculty member made or edited in User management gets the teaching profile Faculty load needs: department, Employee ID (optional) and load ceiling (24 units unless set). All three show beside the role and can be changed later. The ceiling can't go below the units already assigned this semester, and two teachers can't share an Employee ID.
- **Unit limit and overloads:** a student may take up to 25 units a term by default; the limit is changed on the Parameters page. Under Enlistment approvals → Unit overloads, the Registrar can let one student take more for the term, with a reason, and change or remove it later. The student is notified, and each change is in the audit trail. Installations that had no limit get 25 when they update.
- **Owlie AI switch:** the Super Admin turns Owlie AI on or off for everyone under Settings > Owlie AI. It is off until then, **Check connection** confirms the server reaches the AI service (at no cost) before anyone relies on it, and each change is in the audit trail.
- **OJT pace:** OJT monitoring shows each student's estimated finish at their recent pace and flags "At this pace, finishes after the term", so a slow student is noticed while there is time to catch up.
- **Office location and hours:** Clearance setup takes each office's location and office hours (both optional), shown to students on My clearance.
- **Quick notes in the clearance:** above every box where clearance staff write (hold messages, deficiencies, returned proof, settled remarks, and the reasons to decline, waive, reverse, revoke or allow enrolling), buttons fill in a ready-made note with one click, with the office's name already in it. Click more than one to combine them, or change the text before sending. Each office starts with notes that fit it, such as "Unpaid balance" for the Cashier and "Form 138 missing" for Admission.
- **Save as a quick note:** anything typed in those boxes can be saved for the whole office in one click. The Signing queue's tab, now called Quick notes, keeps the office's notes for each box, and also lists what the office has written for several students lately, so it can be saved without typing it again.
- **Quick notes in OJT monitoring:** the Academic Head and the OJT Coordinators fill their remarks with one click when they return or reopen a duty day, return agency details, return the agency's terms or MOA, cancel an MOA, decline a request to end a placement, or terminate one. Ready-made notes come first, such as "Journal too short" and "Address incomplete". "Save as a quick note" keeps a remark for all OJT reviewers, and a remark returned to several students is offered on its own. These are separate from the clearance's quick notes.
- **Quick reasons in enrollment:** buttons above the reason box fill in a ready-made reason with one click when you reject or release a seat request, reject a term activation, allow a unit overload, shift a student's course, or write transferee evaluation remarks. For example "Section full", "Schedule conflict" and "Documents incomplete". The text can still be changed before it is sent.

- **Smoother, calmer motion:** buttons answer a press at once. Menus grow from the button that opened them and shrink back when closed. Side drawers slide back to their edge when closed. Approved or new rows glide into place in Enlistment approvals, Term activations and the signing queue, while sorting and paging stay instant. The busiest tables keep their rows on screen while they refresh, instead of blinking to "Loading…". A loading message or placeholder table appears only when loading takes longer than a moment. Bouncing icons and the dashboard's pulsing step are calmer, and the sign-in and registration pages open faster. With Reduce motion on, dialogs, drawers and menus only fade, briefly.

### Fixes
- Date and time fields now show a focus outline when reached with the Tab key; before, they showed none anywhere in the app.
- Red status chips (On hold, Inactive, warning flags) and the busiest hours on the dashboard's weekly class density chart are now dark enough to read easily.
- Every search box and the Student ID boxes on Assign student number have names that screen readers announce, not only placeholder text.
- Pages that load their data first show their title right away instead of a bare "Loading…".
- Help & about now says that registering makes your SEN-GEN sign-in and emails it to you, instead of asking you to create an account and link it later.
- Help & about no longer says your papers must be complete before you can enlist: once your registration is confirmed you can be cleared for enlistment, and missing papers are handed in later.
- On Clearance status, a signatory office now sees the full notes and amounts only for the offices it signs for; the Academic Head, School Admin and Super Admin still see every office's notes.
- The same holds on the Signing queue and in the Clearance status list and its Excel export: an office checking a student sees another office's deficiency as an item, without its details, amount or proof (the School Admin, who gives the final signature, still sees all).
- An OJT Coordinator's quick notes no longer offer remarks that reviewers wrote for students of programs the coordinator does not handle.
- Owlie turns a link into a link only when it leads to a page you can open; anything else shows as plain words.

- The dashboard's Enlistment by section list no longer mixes up two sections that share a code in the same term.
- The School Admin no longer sees an OJT card on the dashboard or OJT counts, and the server refuses them the OJT pages and File backups as the sidebar already did. OJT is for the Academic Head, the OJT Coordinators and the Super Admin.
- Importing results from Excel works for subjects that several programs share, such as NSTP and general education. They were refused before.
- Pressing Cancel when asked for a reason no longer rejects a term activation.
- A click outside a form, or the Escape key, no longer throws away what you typed without asking.
- Escape closes only the box on top, not the form under it.
- After you sign out, the browser's Back button no longer shows your dashboard to the next person at the computer.
- My schedule marks a class that was moved after the schedule was published, as the certificate of registration already did.
- The Academic Head sees academic records read-only. Recording, importing and closing a term stay with the Registrar.
- A class section can no longer be made for a course that has no curriculum.
- Classes after 6 pm now show on My schedule and on the schedule board. They were left off the calendar.
- A completed transferee evaluation can only be changed after it is reopened.
- Two requirements in use can no longer have the same name, which made a checklist list a paper twice.
- When an email cannot be sent, sign-in, turning on two-step sign-in and changing your email now say so. Before, they said the code or link was emailed.
- After submitting an SIS or requesting a term activation, the page says when the confirmation, the sign-in details or the receipt could not be emailed, instead of saying they are on their way.
- Saving a shiftee's credit evaluation no longer fails once the Registrar decides the rest of the subjects.
- The Reason box in Shift course, and other multi-line boxes in forms, now look like the other inputs, with the same border and focus ring. Shift course also shows how many of the 500 characters are used.
- The server no longer fails to start when an old semester without a school year has the same term as one in the active year.
- Buttons and other controls that showed in Arial (the notification list, the account menu, the Publishing tabs, the curriculum list, "Choose file") now use the system's IBM Plex Sans. Search boxes, filter chips, sort buttons and links change colour smoothly on hover and focus instead of snapping.
- Finalizing and publishing a schedule are refused while it has a room, teacher or block booked in two classes at once. The message names each clash so it can be moved on the board. The preview on Publishing says so too.
- Printing a page (Ctrl+P) leaves out the sidebar, top bar, page buttons and pop-ups, and prints every row of a table, not only the page on screen.
- The published schedule "By week" and "By day" now list classes in time order within each day.
- Help & about now matches the system: the student number at registration and the Student ID later, the papers to bring, who sees OJT Monitoring, the School Admin's clearance approval, shifting to another course, the OJT and Clearance overviews, and more reasons a slot cannot be requested.
- Closing a dialog whose first box is selected on its own (such as Allow a unit overload) now puts the keyboard back on the button that opened it, instead of the top of the page.
- **My SIS** no longer shows an error to staff, who have no Student Information Sheet of their own; it says the page is for students.

### For maintainers

- New public endpoint `GET /api/public/enrollment` (no sign-in): the active term and its stages, the registration and term-activation gates with their reasons, the programs, and the active requirement catalog. It shares nothing about any person and may be cached for a minute. Tests in `PublicEnrollmentTests.cs`.
- The site's address is now `https://stisengen.com`. The student app is built for it by default (`ServerUrl` in `student-app/SENGEN.StudentApp.csproj`), so the next release must be made with `-Required` while the temporary address still works, because installed copies of 1.0.0 only know the temporary one.
- `deploy/make-dev-accounts-seeder.py` writes `deploy/seed-dev-accounts.sql`, run in SSMS on a database you test on: one account for every role (`dev.<role>@stialaminos.local`), with the office staff as signatories of their own clearance office, a faculty member who is the ITP OJT Coordinator, and a student with a confirmed Student Information Sheet. The passwords are in `deploy/seed-dev-accounts-credentials.csv`, which is git-ignored.
- Owlie AI calls Anthropic's Claude API from the server with the official `Anthropic` NuGet package (model `claude-opus-5-6`, set in `Owlie:Model`). Put the key in `Owlie:ApiKey` in `deploy/appsettings.Production.json`, or in `ANTHROPIC_API_KEY`; it never reaches the browser. The help guide Owlie answers from is `SENGENSystem.Server/Features/Owlie/OwlieGuide.md`: update it when a page or rule changes.
- An accessibility check (`sengensystem.client/scripts/a11y-check.js`) can be pasted into the browser console on any page; it was run on every page of every role.
- The server no longer writes every database query to its log (`Microsoft.EntityFrameworkCore.Database.Command` is at Warning in `appsettings.json`); failed queries are still logged.
- The enlistment pages a student opens ask the database fewer questions: with two earlier terms on file, My enlistment 17 → 14, the sections list 17 → 15, recommended subjects 20 → 16, and they no longer grow by one query for every term the school has run. The active term is read once per request (`AppDbContext.ActiveSemesterAsync`, forgotten on every save), the recommender reuses the grades the plan already loaded, and the unfinished-clearance check asks about every earlier term in one query. `QueryBudgetTests` fails if these pages get more queries again, so raise a budget on purpose when a feature needs it.
- My clearance, which refreshes every 20 seconds, and the student dashboard ask the database fewer questions: My clearance 20 → 12 before the request and 19 → 14 while waiting in an office's queue, the dashboard 17 → 15. The unfinished-clearance check for one student ran up to four times a request and now runs once (`ClearanceHolds.ForStudentAsync`, kept with `AppDbContext.RememberAsync`, which forgets on every save; call `Forget()` after an `ExecuteUpdate` if the same request asks again). Covered by `QueryBudgetTests` too.
- Every animation timing and curve is a token in `sengensystem.client/src/motion.css` (read from script through `features/shell/motion.js`); stylesheets no longer type their own. Hover effects apply only on devices that hover. New shared pieces: `useRowGlide` (rows glide in a list), `TableSkeleton` (first load of a table), `.loading-later` (a loading message that waits 200 ms). `dialogExit.js` now also closes side drawers and the bell and account menus. The dialog backdrop no longer blurs the page, which was costly to animate.
- Pages that refresh themselves (the sidebar badges, the bell, the signing queue, My clearance and OJT attendance) stop asking the server while their browser tab is in the background or the phone's screen is off, and refresh once as soon as they are shown again (`features/shell/pollWhileShown.js`). The bell still checks in the background for someone who turned on the notice chime or desktop alerts, since that is how they hear of a new notice.

## 2.0.0 - 2026-12-20

### Students

- **On-the-job training:** send your agency's details, time in and out, write your daily journal with photos, see your duty schedule beside your classes, and get your school papers filled in.
- **Clearance:** request your clearance online, see which office signs next, send proof for anything lacking, and save a certificate that anyone can check by QR code.
- **Android app:** install SEN-GEN on your phone. It updates itself.
- **Request a whole block:** ask for every subject you still need in one block's classes at once.
- An unfinished clearance now stops enrolling for the next term, unless the Academic Head allows it.

### Staff

- **OJT monitoring:** required hours for each program, agencies and their agreements, attendance, journals and completion. The Academic Head can assign faculty members as OJT Coordinators.
- **Clearance:** a signing queue for each office, deficiencies with Excel import, and a block on enrolling next term until it is finished. The Cashier has an account of its own.
- **Role access:** the School Admin and Super Admin choose which functions each role can use.
- **Your work today:** each staff dashboard lists what is waiting, with a link to it.
- **Work on several records at once:** confirm registrations, validate term activations, and record all missing papers of a student in one action.
- **Student numbers from a spreadsheet:** import them after checking every match.
- **Faculty load:** start from the same term of last school year.
- **Optional automation, off until the school turns it on:** approve a seat request that passes every check, clear a student whose papers are complete, and close a term by recording approved subjects as passed.
- **File backups:** finished OJT and clearance files are gathered into a ZIP on a schedule.
- **Section cap:** the Registrar can go past the cap for one section, with a reason.
- Rejected registrations leave the queue and can be restored. Buildings and rooms share one page.

### Fixes

- Pages stay quick with thousands of students, and use less mobile data.
- A lost connection or a server restart no longer signs you out, and the page comes back by itself.
- Dark mode no longer shows white cards, and small text is easier to read in both themes.
- Tables sort the way their columns read, and wide tables scroll on phones.
- An email can no longer be sent twice when the server restarts.

### For maintainers

- The database goes from 47 to 62 migrations. They run at the next start, or with `deploy/migrate.sql`. Back up first.
- `deploy/migrate.sql` no longer fails in SSMS with "Invalid column name 'MigrationId'".
- `deploy/seed-curriculum.sql` adds the ITP, HRA and HRS curricula.
- The version number now comes from one place, and `/api/version` says which version is running.

## 1.0.0 - 2026-12-15

### Students

- Fill in the Student Information Sheet online, and follow your document requirements.
- Request subjects with live seat counts, and checks for conflicts and prerequisites.
- See your class schedule, and get notices in SEN-GEN and by email.

### Staff

- Registrations, document requirements, student numbers, term activations, transferee evaluation and academic records.
- A schedule generator with no room, faculty or section conflicts, a drag-and-drop board, and publishing.
- Academic setup, faculty load, reports in PDF and Excel, user management and the audit trail.
- Bug reports and feedback, with a notice when each one is resolved.
