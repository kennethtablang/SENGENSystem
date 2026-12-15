# CHAPTER V

# SUMMARY, CONCLUSIONS, AND RECOMMENDATIONS

> **Drafting note (delete before submission).** This draft follows the three objectives in Chapter I. The findings for Objectives 1 and 2 come from `SEN-GEN_Revised_Enrollment_v22.docx` and `chapter4features.md`. The ISO/IEC 25010 survey (Objective 3) had not been run when this was drafted, so every survey figure is a placeholder in **[square brackets]**. Replace each one with the actual results from Chapter IV, and pick the interpretation wording that matches them. Do not submit this chapter with the placeholders still in it.

This chapter presents the summary of the study, the summary of findings for each objective, the conclusions drawn from those findings, and the recommendations of the researcher.

---

## Summary

This study, entitled **"SEN-GEN: Student Enrollment and Constraint Satisfaction Problem-Based Generative Class Scheduling Engine for STI Alaminos,"** was conducted to design, develop, and evaluate a web-based system that integrates student enrollment and class scheduling at STI Alaminos. The study was prompted by the institution's reliance on paper-based Student Information Sheets, spreadsheet-based document checklists, manual slot allocation by the Registrar, and class schedules built by hand without automated conflict detection. Together, these practices produced scheduling conflicts, undetected faculty load imbalances, long processing queues, and the requirement that students complete every enrollment step in person.

Specifically, the study sought to:

1. identify the current procedures in student enrollment and class schedule management at STI Alaminos;
2. describe the features of the proposed Student Enrollment with Generative Scheduling System for STI Alaminos; and
3. test the usability of the proposed system using the ISO 25010 software quality standard.

The study employed a **descriptive-developmental research design**. The descriptive dimension documented the existing enrollment and scheduling procedures. The developmental dimension produced SEN-GEN through **Feature-Driven Development (FDD)**, an Agile methodology carried out in five phases: Develop an Overall Model, Build a Features List, Plan by Feature, Design by Feature, and Build by Feature. Primary data were gathered through structured interviews with the Registrar, Admission Officer, Academic Head, and representative faculty members on June 10, 2026, and through direct, non-participatory observation of enrollment operations. Secondary data were gathered through analysis of institutional documents: the Student Information Sheet, the Room Utilization Report, the Class Scheduling Grid or Matrix, the Confirmation of Faculty Loading, the Student Master List, the Student Registration records, and the record of Subjects and Units of Students. Tertiary data came from internet research on published literature. Flowcharts, use case diagrams, an entity relationship diagram, and the database schema were used as analysis and design tools.

SEN-GEN was built as a three-tier web application: a **React JS** client layer with role-differentiated interfaces, an **ASP.NET Core Web API** application layer using **Entity Framework Core**, and a **Microsoft SQL Server** data layer, intended for hosting on **IIS**. Its core is a deterministic, rule-based **CSP-Based Generative Scheduling Engine** that requires no historical training data. System usability was evaluated with an ISO 25010-adapted questionnaire on a five-point Likert scale. The questionnaire was administered to **[45]** purposively selected respondents (**[30]** students, **[10]** faculty members, and **[5]** administrative staff), and the results were interpreted using the average weighted mean.

---

## Summary of Findings

### 1. Current procedures in student enrollment and class schedule management at STI Alaminos

1.1 **Enrollment followed four sequential stages, none of them digitally supported.** These were document submission, registration through the Student Information Sheet (SIS), subject enlistment, and tuition payment. Students had to appear in person at each step.

1.2 **Document submission was tracked manually.** Students submitted Form 137/138, birth certificates, good moral certificates, and other papers to the Admission Officer, who checked them against a spreadsheet checklist. No structured or auditable record showed each enrollee's completion status.

1.3 **Registration used a paper SIS that was later encoded by hand.** The STI network's online portal, apply.sti.edu, was not used by the Admission Officer. It did not present terms and conditions upon submission, did not enforce proper name capitalization, had no validation prompts for incomplete entries, and did not support the requirements checklist the office relied on.

1.4 **Subject enlistment and slot allocation were handled one transaction at a time.** Students visited the Registrar to ask about section availability, while staff verified eligibility, checked capacity, recorded requests, and updated counts by hand.

1.5 **Class schedules were built in spreadsheets without automated conflict detection.** Faculty coordinators prepared the schedules manually. Room double-bookings and faculty conflicts could surface only after the schedule had been communicated, which triggered further corrections and re-notification.

1.6 **Faculty loads were assigned under the institution's internal loading guidelines but were not monitored.** Assignment relied on informal coordination. There was no tool to see load distribution or to detect overloading once loads had been assigned.

1.7 **Information was scattered across separate records.** The institutional documents analyzed (SIS, Student Master List, Student Registration records, Subjects and Units of Students, Room Utilization Report, Class Scheduling Grid, and Confirmation of Faculty Loading) were maintained separately. As a result, no single, real-time view of enrollment, room use, or faculty load was available to the School Administrator or the Academic Head.

### 2. Features of the proposed SEN-GEN system

The developed system delivered **48 features** organized into six functional groups, accessible through role-based interfaces for six institutional roles (School Admin, Academic Head, Registrar, Admission Officer, Faculty Member, and Student) and a Super Admin account.

2.1 **Access and account security.** The system provides:
- secure login with salted password hashing, login throttling, and optional emailed two-factor authentication;
- role-based access control enforced on every screen and API endpoint;
- a single-use, time-limited password reset that does not reveal which accounts exist;
- a forced password change at first login, and revocation of open sessions when a password changes;
- a self-service profile page with confirmed email change.

2.2 **Student enrollment management.** The system provides:
- a public student landing page;
- a digital SIS that follows the official paper form and enforces ALL-CAPS entries, field validation, a PSGC-based address picker, and timestamped terms-and-privacy consent;
- automatic student account provisioning;
- term activation for returning students;
- Registrar confirmation of SIS records, with duplicate flagging;
- a configurable admission requirements catalog, with a per-student document checklist that supports import, export, and email reminders;
- official student number assignment;
- transferee credit evaluation;
- academic records of passed, failed, and dropped subjects;
- ETL-based pre-enrollment import from .xlsx files, with duplicate detection and a row-by-row report;
- single and bulk pre-authorization;
- an enrollment stage control that governs which actions are allowed at each stage of the term.

2.3 **Academic setup.** The system provides management of school years and semesters (one active term at a time), buildings and rooms classified by room kind (lecture room, computer laboratory, kitchen laboratory), versioned subjects and curricula with prerequisites, class sections, and printable curriculum prospectuses.

2.4 **Generative class scheduling and faculty load.** The system provides:
- **Faculty load management** that refuses assignments beyond each member's maximum units and records preferred teaching windows.
- **A CSP-Based Generative Scheduling Engine** that places every allocated class into a room and time slot.
  - *Hard constraints:* no room, faculty, or section double-booking; room capacity, faculty load ceilings, and the correct room kind are respected.
  - *Soft constraints (optimized):* faculty time preferences, fewer idle gaps, and right-sized rooms.
  - *Curriculum handling:* lecture–laboratory subjects are scheduled as two separate meetings, prerequisite ordering is checked, and co-requisites are offered together.
  - *Speed:* typical runs finish in under 30 seconds.
- Schedule review and finalization.
- **A drag-and-drop Schedule Board** for manual overrides, with live conflict detection and a weekly hours tracker.
- Amendment flagging, with automatic notification of the affected faculty and students.
- Schedule publishing and distribution by class, by week, and by day.

2.5 **Student subject enlistment.** The system provides:
- a student enlistment portal that computes each student's owed subjects for the term and shows published sections with live seat counts;
- server-side refusal of any request that breaks the rules on pre-authorization, enrollment stage, prerequisites, schedule overlap, unit ceiling, or the **40-student section cap** (the cap is also enforced in the database);
- a Registrar approval workflow with bulk approval and audited capacity overrides;
- a downloadable Certificate of Registration;
- personal timetables for students and faculty.

2.6 **Administration, reports, and analytics.** The system provides:
- a semester-aware dashboard tailored to each role, including a scheduling transparency panel;
- five semester-scoped reports exportable to Excel, with live refresh: validated registrations, enlistment results, faculty load summary, room utilization, and document checklist completion;
- room utilization analysis;
- faculty load reports that reproduce the school's Confirmation of Faculty Loading form;
- automated email and in-app notifications through a retrying outbox;
- user management and configurable system parameters;
- an audit trail covering more than 64 action types;
- a bug report and feedback channel that thanks each reporter and emails them when the report is resolved or closed; and
- a built-in ISO/IEC 25010 evaluation survey.

2.7 **Deliberate exclusions.** As defined in the Scope and Limitation, tuition payment and financial transactions, grade recording, document upload, machine learning-based prediction, and integration with apply.sti.edu and external government portals were excluded.

### 3. Usability of the proposed system using ISO 25010

> Replace every bracketed value below with the results reported in Chapter IV.

3.1 The respondents rated SEN-GEN across the six ISO 25010 quality characteristics as follows:

| Quality characteristic | Students | Faculty | Admin staff | Overall WM | Interpretation |
|---|---|---|---|---|---|
| Functional suitability | [x.xx] | [x.xx] | [x.xx] | [x.xx] | [Excellent / Very Good / …] |
| Performance efficiency | [x.xx] | [x.xx] | [x.xx] | [x.xx] | [ ] |
| Usability | [x.xx] | [x.xx] | [x.xx] | [x.xx] | [ ] |
| Reliability | [x.xx] | [x.xx] | [x.xx] | [x.xx] | [ ] |
| Maintainability | [x.xx] | [x.xx] | [x.xx] | [x.xx] | [ ] |
| Portability | [x.xx] | [x.xx] | [x.xx] | [x.xx] | [ ] |
| **Overall** | **[x.xx]** | **[x.xx]** | **[x.xx]** | **[x.xx]** | **[ ]** |

*Scale: 4.50–5.00 Excellent; 3.50–4.49 Very Good; 2.50–3.49 Good; 1.50–2.49 Fair; 1.00–1.49 Poor.*

3.2 The highest-rated characteristic was **[characteristic]**, with a weighted mean of **[x.xx]** (**[interpretation]**). The lowest-rated was **[characteristic]**, with **[x.xx]** (**[interpretation]**).

3.3 The overall weighted mean of **[x.xx]** was **[above / below]** the 4.00 threshold that Leite (2025) associated with continued use of academic management systems beyond the first academic year. It was also **[within / outside]** the 4.11–4.55 range reported for comparable systems in the reviewed literature (Bellio et al., 2022; Gozali et al., 2022; Diallo et al., 2024).

3.4 Among respondent groups, **[group]** gave the highest overall rating (**[x.xx]**), and **[group]** the lowest (**[x.xx]**). *[Add the main themes from the respondents' open-ended comments, if any.]*

---

## Conclusions

Based on the findings of the study, the following conclusions were drawn:

1. **The current enrollment and scheduling procedures at STI Alaminos were manual, fragmented, and dependent on in-person transactions.** The use of paper SIS forms, spreadsheet checklists, manual slot allocation, and hand-built schedules caused the inefficiencies identified in the background of the study: scheduling conflicts discovered late, faculty loads that could not be monitored, duplicated encoding, and unequal access for students who could not report on campus. The Admission Officer's decision not to use apply.sti.edu confirmed that the institution needed a purpose-built registration and enlistment platform rather than the existing generic portal.

2. **SEN-GEN successfully integrated the first three stages of enrollment with generative class scheduling in a single, role-differentiated platform.**
   - The digital SIS, the configurable requirements checklist, ETL-based pre-enrollment, and pre-authorization replaced the paper and spreadsheet workflow with validated, auditable records. This directly addressed the documented deficiencies of apply.sti.edu.
   - The CSP-Based Generative Scheduling Engine showed that a deterministic, rule-based artificial intelligence approach can produce conflict-free schedules that respect room kinds, room capacity, and faculty load ceilings, without the historical data that machine learning would require.
   - The student enlistment portal, with live seat counts and server-enforced rules (including the 40-student cap), allowed students to enlist online at any time instead of queuing at the Registrar's office.
   - The semester-aware dashboard, reports, faculty load reports, notifications, and audit trail gave administrators the visibility and accountability that the manual process lacked.
   - The system therefore achieved the purpose stated in the Conceptual Framework of turning institutional requirements and data into efficient enlistment, optimized scheduling, and data-driven decision making.

3. **The respondents rated SEN-GEN [Excellent / Very Good] in overall software quality under ISO 25010.** *(Adjust to the actual result.)* With an overall weighted mean of **[x.xx]**, the system **[met / did not meet]** the 4.00 benchmark for sustained institutional adoption. This indicates that SEN-GEN is **[functionally suitable, usable, reliable, and acceptable]** to its intended users. The ratings support the use of Feature-Driven Development with continuous stakeholder involvement as an effective approach to building academic information systems for small-to-medium Philippine private institutions.

4. **Overall, SEN-GEN is a feasible, institutionally appropriate solution to the enrollment and scheduling problems of STI Alaminos.** It addresses the gap noted in the literature: few purpose-built, fully integrated enlistment and scheduling systems exist for small-to-medium private technical-vocational institutions, for which commercial enterprise platforms are neither affordable nor operationally suitable.

---

## Recommendations

Based on the findings and conclusions, the researcher recommends the following:

1. **For STI Alaminos.** Adopt SEN-GEN for an actual enrollment period. Begin with a pilot program or year level before full deployment, and deploy it on the institution's IIS server with scheduled database backups.

2. **For the Registrar, Admission Officer, and Academic Head.** Hold orientation sessions before each enrollment period. Keep the requirements catalog, curricula, rooms, time slots, and faculty load limits up to date in the system, since the scheduling engine and the enlistment rules depend on accurate institutional data.

3. **For the School Administrator.** Use the semester-aware dashboard, room utilization analysis, and faculty load reports as a regular basis for room reallocation and load-balancing decisions, and review the audit trail periodically.

4. **For students and faculty.** Use the online SIS, the enlistment portal, and *My Schedule* in place of in-person transactions, and report issues through the proper office so the system can be improved.

5. **For future developers and researchers.**
   - Integrate tuition assessment and payment so that all four enrollment stages are digital.
   - Add secure online document upload to complement the in-person checklist.
   - Integrate with the student-records system so that official student numbers and grades are exchanged automatically.
   - Develop a dedicated mobile application with push notifications.
   - Once several semesters of structured enlistment data exist, explore predictive features such as demand-based section planning on top of the existing CSP engine.
   - Conduct load testing under peak enrollment conditions.
   - Replicate the evaluation in other STI campuses or similar institutions to test whether the findings generalize.
