# Manuscript To Be Fixed: SEN-GEN_Revised_Enrollment_v37.docx

Checked on 15 December 2026 against v35, and still current for v37 (v36 added the SIS privacy notice as Plate 4.8 and renumbered the later plates by one; v37 updated Features 11 and 12 for SIS editing, with no new plates). Every item below is still red text (FF0000) or an open decision in the manuscript.

How to use this list:

- After filling in a red item, change its text color to black (Automatic).
- After editing, press **Ctrl+A** and then **F9** in Word to refresh the Table of Contents, List of Tables, List of Figures and List of Plates page numbers.
- The two bracketed parts in the References ("[OUR advisory]" in Ateneo de Manila University, 2023, and "[Document analysis methodology in the digital age]" in Kavun et al., 2026) are correct APA style and do **not** need fixing.

---

## 1. Run the evaluation first (this unlocks most of the list)

Most red items in Chapters IV and V and in Appendix F are **sample values** (4.42, 4.60, 4.29 and so on). They are not real results and must be replaced with the actual survey results. Do these first:

- [ ] Have the three IT experts validate the questionnaire (Appendix E).
- [ ] Administer the ISO 25010 survey to the respondents.
- [ ] Tally the responses (Appendix F) and compute the weighted means.
- [ ] Run the scheduling engine tests and record them (Appendix J).
- [ ] Collect the baseline measures from the registrar's office (Table 4.2).

---

## 2. Front matter

### Approval Sheet
- [ ] Date of the oral examination and the grade: "Approved by the Panel of Examiners on **[date of oral examination]** with a grade of **[____]**."
- [ ] Name of the Chairperson: **[NAME]**.
- [ ] Names of the two Members: **[NAME] [NAME]**.
- [ ] Name of the Dean: **[NAME OF DEAN]**.
- [ ] Date: **[__________]**.

### Abstract
- [ ] Results sentence: "The system was evaluated by 45 purposively selected respondents (30 students, 10 faculty members, and 5 administrative staff)… overall weighted mean of 4.42, interpreted as Very Good, with security rated highest…" Replace it with the actual number of respondents, the breakdown by group, the overall mean and the highest and lowest characteristics.

### Acknowledgment
- [ ] Panel members: **[Name], [Name], and [Name]**.
- [ ] Dean of the School of Professional Studies: **[Name of Dean]**.
- [ ] STI College Alaminos School Administrator: **[Name of School Administrator]**.
- [ ] English editor: **[Name of Editor]**.
- [ ] Family members: **[names]**.
- [ ] Confirm or reword the closing line: "Above all, to the Almighty God, for the strength and wisdom to complete this work." It is red only so you can check that the wording is how you want it.

### Dedication
- [ ] Confirm or reword "and to the Almighty God, / the source of all wisdom and strength." It is also red only for your confirmation.

---

## 3. Chapter III: Methodology

- [ ] **Instrumentation and Data Collection:** confirm the interviewee, "**[one designated staff member of the registrar's office]**". Name the position, for example the Registrar or a registrar's staff member, not the person.

---

## 4. Chapter IV: Discussion of Findings

### Current Procedures in Student Enrollment and Class Schedule Management
- [ ] Remove the note "**[Verify the order of steps in Figures 4.1 to 4.5 against the interview notes, particularly when the class schedule is plotted relative to enlistment.]**" after you have checked the five flowcharts against your interview notes. If a step is out of order, tell Claude which one so the flowchart can be redrawn.
- [ ] **Table 4.2, Baseline Indicators of the Current Process:** fill in **[__ minutes]**, **[__ minutes]**, **[__ sections]**, **[__ days]**, **[__ conflicts]** and **[__ faculty]** with the measures from the registrar's office.

### Generative Class Scheduling and Faculty Load
- [ ] **Table 4.6, Results of Schedule Generation Tests:** fill in all seven columns for each of the three test runs:
  - First Semester data
  - Second Semester data
  - Stress test (2x sections)

### Administration, Reports, and Analytics
- [ ] **Table 4.7, Technology Stack of SEN-GEN:** replace **[SMTP provider used]**. The system's configuration sends email through **Gmail SMTP (smtp.gmail.com)**, so "Gmail SMTP" can go here.

### Software Quality of SEN-GEN Based on ISO 25010
- [ ] **Table 4.9, Distribution of Respondents:** the actual counts and percentages. These replace [30] [66.67%] [10] [22.22%] [5] [11.11%] [45] [100.00%].
- [ ] Questionnaire validation paragraph: the experts' actual rating, replacing **[Very Satisfactory]**, and the reliability value, replacing **[0.xx]**.
- [ ] **Tables 4.11 to 4.18**, the evaluation of each characteristic: replace every red value in each table (each item's mean per respondent group, the weighted mean and the description) with the actual results.

  | Table | Characteristic | Item to fix |
  |---|---|---|
  | 4.11 | Functional Suitability | values and interpretation |
  | 4.12 | Performance Efficiency | values and interpretation |
  | 4.13 | Compatibility | values and interpretation |
  | 4.14 | Usability | values and interpretation |
  | 4.15 | Reliability | values and interpretation |
  | 4.16 | Security | values and interpretation |
  | 4.17 | Maintainability | values and interpretation |
  | 4.18 | Portability | values and interpretation |

- [ ] The paragraph after each of Tables 4.11 to 4.18:
  - Update the red description and mean values.
  - Replace "**[Explain this rating based on the respondents' comments.]**" with one or two sentences on why the respondents rated it so. There are 8 of these.
- [ ] **Table 4.19, Summary of the ISO 25010 Evaluation:** all means, descriptions and ranks, from Tables 4.11 to 4.18.
- [ ] Paragraph after Table 4.19: overall AWM, the highest and lowest characteristics, and the ratings of each respondent group.
- [ ] Comparison with related studies: replace "SEN-GEN's overall rating of **[4.42]**…" and remove "**[Revise this comparison once the actual results are available.]**".

---

## 5. Chapter V: Summary, Conclusions, and Recommendations

### Summary
- [ ] Respondents: **[45] [30] [10] [5]** (total, students, faculty members, administrative staff).
- [ ] Baseline findings: "an average of **[__]** minutes per student…, **[__]** days to build the semester schedule, and **[__]** conflicts corrected after release". Use the same values as Table 4.2.
- [ ] Engine test findings: "**[0]** hard-constraint violations and satisfied **[__]** percent of soft constraints in **[__]** seconds". Use the same values as Table 4.6.
- [ ] Evaluation findings:
  - Overall mean and description (4.42, Very Good).
  - Highest characteristic (4.60, Excellent) and lowest characteristic (4.29, Very Good).
  - "**[group]** gave the highest overall rating (**[x.xx]**) and **[group]** the lowest (**[x.xx]**)."
  - "**[Add the main themes from the respondents' open-ended comments, if any.]**"

### Conclusions
- [ ] Third conclusion: "The respondents rated SEN-GEN Very Good… overall weighted mean of 4.42… with maintainability as the main area for improvement. **[Adjust to the actual results.]**"

### Recommendations
- [ ] "To enhance quality and security, the developer may improve **maintainability**, the lowest-rated characteristic…" If the actual lowest-rated characteristic is different, change it here.

---

## 6. Appendices

### Appendix A: Letter of Request
- [ ] **[Date]**.
- [ ] **[Name of School Administrator]**. It appears twice, in the address and in the "Noted by" line.
- [ ] Salutation: **[Sir/Madam]**.

### Appendix B: Informed Consent and Data Privacy Notice
- [ ] Time needed: "about **[15 to 20]** minutes". Confirm after a trial run.
- [ ] Retention period: **[one year]**. Confirm with your adviser or the school's data privacy officer.
- [ ] Researcher contact: **[email address / mobile number]**.

### Appendix E: Validation Sheet for the Survey Questionnaire
- [ ] Validator table: **[Name] [Name] [Name]** and **[Position] [Position] [Position]** of the three IT experts. Each one signs and dates the sheet.

### Appendix F: Tally and Computation of the Weighted Mean
- [ ] Sample computation for Item 1: replace the example frequencies (20, 20 and 5 of 45) with the actual tally of Item 1.
- [ ] Tally table: fill in f(5) to f(1), Σfx and WM for all 11 items. Also replace N = **[45]** if the actual number of respondents differs.

### Appendix J: Scheduling Engine Test Log
- [ ] Fill in a row for each test run: date, dataset, sections, time (s), hard violations, soft satisfied (%) and remarks. The totals must agree with Table 4.6.

### Appendix K: Certificate of English Editing
- [ ] "Issued this **[day]** of **[month, year]** at **[place]**."
- [ ] Editor's name: **[Name of Editor]**.
- [ ] Editor's position and credentials: **[Position / Credentials]**.

---

## 7. Other things to check (not red in the manuscript)

- [ ] **Possibly real student names in the plates.** Plate 4.12 (Registration list), the user management screenshot and other plates show student names that are not obviously test data. If any of them belong to real students, ask Claude to hide them and recapture the screenshots (Data Privacy Act). Your own test record and personal email addresses have already been hidden.
- [ ] **Survey screenshots.** After the survey is run, recapture the survey results screen (Plate 4.49) so that it shows real responses.
- [ ] **Your own figures.** Figures 1.1, 3.1 and 3.2 were not redrawn. Check that their text is readable when printed.
- [ ] **Hardware and smartphone requirements** (Tables 4.20 and 4.21) are typical specifications for a web system. If you tested on particular computers or phones, adjust the values to match them.
- [ ] **Final page check.** Before printing, open the PDF and look for headings left at the bottom of a page and for large white spaces. For example, page 155 has white space because Table 4.23 is kept whole on the next page.
