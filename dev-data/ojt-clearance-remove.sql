/* Undoes ojt-clearance-seed.sql on a development database.
   Deletes every OJT and clearance record of the test students below for the active term, including
   anything added to them while testing, and puts back IT103, its seats and the clearance dates.
   Accounts, registrations and other enlistments are not touched. */
SET NOCOUNT ON; SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON;
IF DB_NAME() NOT LIKE 'SENGEN%' THROW 50000, 'This is not a SEN-GEN development database.', 1;

DECLARE @term uniqueidentifier = (SELECT Id FROM Semesters WHERE IsActive = 1);
DECLARE @who TABLE (Id uniqueidentifier PRIMARY KEY);
INSERT @who SELECT Id FROM StudentRegistrations
 WHERE StudentNumber IN ('2026-000003','2026-000005','2026-000006','2026-000007','2026-000008','2026-000012','2026-000016');

BEGIN TRAN;
DELETE c FROM Clearances c JOIN ClearancePeriods p ON p.Id = c.PeriodId AND p.SemesterId = @term WHERE c.StudentRegistrationId IN (SELECT Id FROM @who);
DELETE FROM Deficiencies WHERE SemesterId = @term AND StudentRegistrationId IN (SELECT Id FROM @who);
DELETE FROM ClearanceNoteTemplates WHERE CAST(Id AS char(36)) LIKE '5EED0000-%';
DELETE FROM StudentOjts WHERE SemesterId = @term AND StudentRegistrationId IN (SELECT Id FROM @who);
DELETE FROM ResumeProfiles WHERE CAST(Id AS char(36)) LIKE '5EED0000-%';
DELETE FROM HostEstablishments WHERE CAST(Id AS char(36)) LIKE '5EED0000-%' AND Id NOT IN (SELECT HostEstablishmentId FROM OjtPlacements);
DELETE r FROM StudentSubjectRecords r JOIN Subjects s ON s.Id = r.SubjectId AND s.Code = 'IT103'
 WHERE r.SemesterId = @term AND r.Remarks LIKE 'OJT completed%' AND r.StudentRegistrationId IN (SELECT Id FROM @who);

DECLARE @gone TABLE (SectionId uniqueidentifier, Status nvarchar(40));
DELETE FROM SlotRequests OUTPUT deleted.SectionId, deleted.Status INTO @gone WHERE CAST(Id AS char(36)) LIKE '5EED0000-%';
UPDATE x SET EnrolledCount = x.EnrolledCount - g.n
  FROM Sections x JOIN (SELECT SectionId, COUNT(*) n FROM @gone WHERE Status = 'Approved' GROUP BY SectionId) g ON g.SectionId = x.Id;
UPDATE Subjects SET IsInternship = 0 WHERE Code = 'IT103';
UPDATE ClearancePeriods SET OpenDate = '2026-12-01', CloseDate = '2026-12-18' WHERE SemesterId = @term AND ClearanceTypeId = 'C1EA0000-0000-4000-8000-000000000001';
COMMIT;
PRINT 'OJT and clearance test data removed.';
