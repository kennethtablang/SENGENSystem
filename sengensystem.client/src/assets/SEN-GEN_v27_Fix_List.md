# SEN-GEN Manuscript: Fix List for v27

Page numbers refer to `SEN-GEN_Revised_Enrollment_v27.docx`. Fixes so far are saved in `SEN-GEN_Revised_Enrollment_v28.docx` (v27 is unchanged).

---

## 1. Capture the 9 missing screenshots

Each of these is a red box in Chapter IV. Capture them the same way as the existing ones: full browser window at 2160 × 1350, PNG, using the same naming pattern.

| Done | Figure | Page | Screen to capture | Suggested file name |
|---|---|---|---|---|
| [x] | 4.7 | 70 | Forced password change on first login (student with a temporary password) | `fig4-04-forced-password-change.png` |
| [x] | 4.11 | 73 | Account provisioning email with the temporary password (open the email in the inbox) | `fig4-08-provisioning-email.png` |
| [x] | 4.15 | 76 | My SIS page (student view, while waiting for Registrar confirmation) | `fig4-12-my-sis.png` |
| [x] | 4.33 | 94 | Amended class on the Schedule Board plus the amendment notice (email or bell notice) | `fig4-30-schedule-amendment.png` |
| [x] | 4.35 | 95 | Subject Enlistment page showing published sections with live seat counts | `fig4-32-subject-enlistment.png` |
| [x] | 4.37 | 96 | My Subjects page and the Certificate of Registration PDF | `fig4-34-my-subjects-cor.png` |
| [x] | 4.46 | 104 | User Management page (Super Admin) | `fig4-43-user-management.png` |
| [x] | 4.47 | 105 | System Parameters page (Super Admin) | `fig4-44-system-parameters.png` |
| [x] | 4.51 (was 4.50) | 107 | ISO/IEC 25010 survey results page and the questionnaire | `fig4-48-iso-survey.png` |

**Tips**
- Use realistic sample data, with no real student names, emails or birth dates (Data Privacy Act).
- For 4.33, 4.37 and 4.50, two images side by side or stacked are fine; label them (a) and (b) in the caption.
- **Progress in v28:** 6 of 9 are inserted (4.7, 4.11, 4.15, 4.33, 4.35, 4.37), sized like the other screenshots, using a sample student (Bianca Joy Santos, 2026-000016). 4.46, 4.47 and 4.50 are Super Admin pages and still need capturing. The page-number check was re-run after the 6 went in: 0 mismatches.
- **Done in v34 (from v33):** all 9 are inserted. The survey figure is now **4.51**, because a new **Figure 4.50 (Bug Reports and Feedback)** was added with new feature 47 (bug report and feedback with resolution notices); the survey module is now feature 48 and the system has 48 features. The survey results panel shows the page before any responses; recapture it after the survey is run. The User Management screenshot shows only staff accounts.
- **Correction:** my earlier note listed Figure 4.32 as missing. The missing one is **4.33** (Amended Class). Figure 4.32 (Schedule Board) is already in the document.

**To insert:** send me the PNGs and I will place them, or in Word click the red box, delete it, and use Insert > Pictures (width about 5.6 in, centered, caption kept below).

---

## 2. Make the To-Be flowcharts (Appendix G, page 138)

| Done | Figure | What it should show |
|---|---|---|
| [x] | G.1 | **Enrollment in SEN-GEN:** landing page, then the digital SIS or term activation, account provisioning, the Admission Officer's document checklist, student number assignment, the Registrar's confirmation and pre-authorization, online subject enlistment, Registrar approval, COR, and the Cashier (outside the system). |
| [x] | G.2 | **Schedule generation and publishing:** academic setup (terms, rooms, subjects, sections), faculty load assignment, CSP engine run, the "conflicts?" check leading to the Schedule Board override, finalize, publish, notifications, and amendment with re-notification. |

- Use the same style as the As-Is flowcharts (Figures 4.1 and 4.2) so the before and after can be compared.
- Use the same role colors and legend, with the Academic Head (not a Faculty Coordinator).
- Do not use em dashes in any labels.

**Done in v28.** Inserted at Appendix G. Source PNGs: `diagrams/flowchart-tobe-1-enrollment.png` and `diagrams/flowchart-tobe-2-scheduling-publishing.png`.

---

## 3. Em dashes in the screenshots (optional)

The diagrams are already fixed. A text-recognition scan found "—" in the screenshots below. These are most likely empty-value markers in the system's tables, and it may have flagged a few by mistake.

**Recommended fix:** in the React app, replace the empty-value marker `—` with `-`, `N/A` or a blank, then recapture. Do not edit the images by hand, because the screenshots should show the real system.

| Done | Figure | Screenshot file |
|---|---|---|
| [ ] | 4.8 | fig4-05-profile |
| [ ] | 4.9 | fig4-06-landing-page |
| [ ] | 4.10 | fig4-07-sis-registration |
| [ ] | 4.12 | fig4-09-term-activation |
| [ ] | 4.13 | fig4-10-term-activation-validation |
| [ ] | 4.14 | fig4-11-registrations |
| [ ] | 4.16 | fig4-13-requirements-catalog |
| [ ] | 4.17 | fig4-14-document-checklist |
| [ ] | 4.19 | fig4-16-transferee-evaluation |
| [ ] | 4.20 | fig4-17-academic-records |
| [ ] | 4.22 | fig4-19-pre-authorization |
| [ ] | 4.23 | fig4-20-enrollment-stage |
| [ ] | 4.24 | fig4-21-school-years-semesters |
| [ ] | 4.25 | fig4-22-rooms |
| [ ] | 4.27 | fig4-24-class-sections |
| [ ] | 4.28 | fig4-25-prospectus |
| [ ] | 4.30 | fig4-27-generate-schedule |
| [ ] | 4.31 | fig4-28-schedule-review |
| [ ] | 4.32 | fig4-29-schedule-board |
| [ ] | 4.34 | fig4-31-publishing |
| [ ] | 4.36 | fig4-33-approvals |
| [ ] | 4.39 | fig4-36-dashboard |
| [ ] | 4.40 | fig4-37-scheduling-transparency |
| [ ] | 4.41 | fig4-38-reports |
| [ ] | 4.42 | fig4-39-room-utilization |
| [ ] | 4.43 | fig4-40-faculty-load-reports |
| [ ] | 4.45 | fig4-42-outbox |
| [ ] | 4.48 | fig4-45-audit-trail |
| [ ] | 4.49 | fig4-46-settings-help, fig4-46b-help |

---

## 4. Confirm the RA 10844 reference year

- [x] The references list: *Department of Information and Communications Technology Act of 2015, Republic Act No. 10844 (2016).*
- The law is named "of 2015" but was approved in 2016. Check the date on the Official Gazette or the Lawphil copy, then keep **(2016)** or change it to match the format your adviser wants.
- **Confirmed:** RA 10844 was approved on May 23, 2016. Keep **(2016)**.

---

## 5. Final pass in Word (after items 1 to 4)

- [ ] Replace every **red placeholder** (survey results, baseline values, test runs, names in the Acknowledgement and Dedication, adviser and panel names), then change the font color back to black.
- [x] Delete the "Note to researcher" line at the start of Chapter IV.
- [x] Check that Figure 1.1 (Research Paradigm) really falls on **page 12**, as listed in the List of Figures. **It is on page 13; corrected in v28.**
- [x] Update page numbers in the **Table of Contents, List of Tables and List of Figures**. **Done in v34:** they are PAGEREF fields since v33; the new List of Figures entry 4.50 now points at its own caption, and all fields were updated and checked against the real pages. After later edits, press Ctrl + A then F9 in Word to refresh them.
  - **Updated in v28:** 6 typed numbers were wrong and are corrected: Scope and Limitation 14, Significance of the Study 17, Definition of Terms 19, Table 4.3 page 61, Table 4.9 page 107, Figure 1.1 page 13. **Run the check again after the 9 screenshots go in**, because they will push the later pages.
- [x] Search the whole document for `—` (Ctrl + H) to confirm there are no em dashes left in the text. **None found in v28.**

---

## 6. Done in v35 (15 December 2026)

- [x] Chapters IV and V follow the format and structure of the basis chapters (`BasisChapter 4.pdf`, `BasisChapter 5.pdf`):
  - Current procedures are described area by area with run-in headings, each with its own flowchart (Figures 4.1 to 4.5). Old Table 4.1 (stage table) is replaced by these paragraphs.
  - The features are shown as **Plates 4.1 to 4.48**: picture first, caption below, then the description, which ends by introducing the next plate. A **List of Plates** follows the List of Figures.
  - The ISO 25010 evaluation now has a run-in definition and its own table for each characteristic (Tables 4.11 to 4.18, with a legend line), then the summary (Table 4.19).
  - New sections at the end of Chapter IV: Hardware Requirements (Table 4.20), Smartphone Requirements (Table 4.21) and Software Requirements (Table 4.22).
  - Chapter V is prose only: Summary (with one findings paragraph per objective), Conclusions, and Recommendations ("Firstly", "Furthermore" and so on). The numbered lists and Table 5.1 are removed.
- [x] All diagrams were redrawn to print at a readable size: as-is flowcharts, use case diagrams, ERD, schemas (one figure per module, key columns only; types and nullability stay in Table I.1), to-be flowcharts and the ISO model.
- [x] All Chapter IV screenshots were recaptured zoomed (980 px window, large text, collapsed sidebar).
- [ ] Fill the new red placeholders: client hardware and smartphone specifications (Tables 4.20 and 4.21), the Visual Studio version (Table 4.22), and the explanation sentence after each characteristic table.
- [x] Chapter IV is titled **DISCUSSION OF FINDINGS**, as in the basis (heading and Table of Contents entry).
- [x] Hardware (Table 4.20) and smartphone (Table 4.21) requirements finalized as Minimum and Recommended columns; Visual Studio 2026 in Table 4.22; new Table 4.23 Supported Web Browsers (Chrome/Edge 111, Firefox 114, Safari 16.4, from the Vite build target); use case diagrams (Figure 4.6, H.1 to H.7) re-rendered so the stick figures no longer cover the actor names.

## 7. Done in v36 (15 December 2026)

- [x] New Plate 4.8, Privacy and Security Notice of the Digital SIS, under Feature 7, with a description paragraph (FR-SIS-15). Feature 7 now ends by pointing to it, and the new paragraph carries the transition to Feature 8.
- [x] Plates 4.8 to 4.48 renumbered to 4.9 to 4.49 in the text, captions and List of Plates; the List of Plates has the new 4.8 entry. Still 48 features. Page numbers checked: 121 of 121.

## 8. Done in v37 (15 December 2026)

- [x] Feature 11 rewritten: the Registrar and the Admission Officer both correct SIS details (Edit details); the student is notified; only the Registrar changes the email, confirms or rejects (FR-SIS-17).
- [x] Feature 12 rewritten: students update their SIS at any time unless rejected; each update notifies the Admission Officer, Registrar and Super Admin and is audited with old and new values (FR-SIS-13, FR-SIS-16).
- [x] Feature list table row 11 adds the Admission Officer; the roles table adds SIS corrections to the Admission Officer and Registrar rows.
- [x] Plates 4.12 (drawer in edit mode) and 4.13 (editable My SIS) recaptured with sample data. Figure 4.6 and Figures H.1 and H.3 re-rendered (Admission Officer linked to the digital SIS; student "View and update own SIS" includes the staff notification). Still 222 pages; page numbers checked: 121 of 121.
