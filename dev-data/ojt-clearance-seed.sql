/* Test data for OJT Monitoring and Student Clearance, on students ALREADY registered in the
   development database. Development only. Safe to run again: it clears its own records first.

     sqlcmd -S "(localdb)\MSSQLLocalDB" -d SENGEN -I -b -i dev-data/ojt-clearance-seed.sql

   Undo: ojt-clearance-remove.sql. Passwords and accounts are never changed, no email is queued.
   No clearance is given to students whose address belongs to someone else, so testing cannot email them. */
SET NOCOUNT ON; SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON;
IF DB_NAME() NOT LIKE 'SENGEN%' THROW 50000, 'This is not a SEN-GEN development database.', 1;
GO
:r dev-data/ojt-clearance-remove.sql
GO
SET NOCOUNT ON; SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON;
DECLARE @term uniqueidentifier = (SELECT Id FROM Semesters WHERE IsActive = 1);
DECLARE @period uniqueidentifier = (SELECT Id FROM ClearancePeriods WHERE SemesterId = @term AND ClearanceTypeId = 'C1EA0000-0000-4000-8000-000000000001');
DECLARE @subject uniqueidentifier = (SELECT Id FROM Subjects WHERE Code = 'IT103');
DECLARE @section uniqueidentifier = (SELECT TOP 1 Id FROM Sections WHERE SubjectId = @subject AND SemesterId = @term ORDER BY EnrolledCount DESC, SectionCode);

DECLARE @w TABLE (K char(1) PRIMARY KEY, No nvarchar(20), Id uniqueidentifier);
INSERT @w (K, No) VALUES ('K','2026-000012'),('B','2026-000016'),('A','2026-000005'),('E','2026-000006'),
                         ('G','2026-000007'),('O','2026-000008'),('P','2026-000003');
UPDATE w SET Id = r.Id FROM @w w JOIN StudentRegistrations r ON r.StudentNumber = w.No AND r.Status = 'Confirmed' AND r.SemesterId = @term;
DECLARE @o TABLE (N int PRIMARY KEY, OfficeId uniqueidentifier, UserId uniqueidentifier, Who nvarchar(200));
INSERT @o SELECT o.SignOrder, o.Id, u.Id, u.FirstName + ' ' + u.LastName
  FROM ClearanceOffices o CROSS APPLY (SELECT TOP 1 u.* FROM ClearanceSignatories s JOIN Users u ON u.Id = s.UserId WHERE s.OfficeId = o.Id ORDER BY s.IsSubstitute, s.CreatedAtUtc) u
 WHERE o.IsActive = 1;
IF EXISTS (SELECT 1 FROM @w WHERE Id IS NULL) OR (SELECT COUNT(*) FROM @o) <> 5 OR @period IS NULL OR @section IS NULL
   THROW 50001, 'A student, office, clearance period or IT103 section this script needs is missing. Nothing was added.', 1;
DECLARE @head uniqueidentifier = (SELECT UserId FROM @o WHERE N = 4), @sa uniqueidentifier = (SELECT UserId FROM @o WHERE N = 5);

BEGIN TRAN;
-- Setup: IT103 is the OJT subject; the clearance stays open long enough to test.
UPDATE Subjects SET IsInternship = 1 WHERE Id = @subject;
UPDATE ClearancePeriods SET OpenDate = '2026-12-01', CloseDate = '2027-01-08', UpdatedAtUtc = SYSUTCDATETIME() WHERE Id = @period;

-- Seats in IT103 for the test students who have none.
INSERT SlotRequests (Id, StudentRegistrationId, SectionId, Status, RequestedAtUtc, DecidedAtUtc)
SELECT CAST('5EED0000-0000-4000-8001-00000000000' + CAST(ROW_NUMBER() OVER (ORDER BY K) AS varchar(1)) AS uniqueidentifier),
       Id, @section, 'Approved', '2026-08-03T01:00:00', '2026-08-04T01:00:00'
  FROM @w w WHERE K IN ('K','A','E','G','P')
   AND NOT EXISTS (SELECT 1 FROM SlotRequests q JOIN Sections x ON x.Id = q.SectionId AND x.SubjectId = @subject AND x.SemesterId = @term
                    WHERE q.StudentRegistrationId = w.Id AND q.Status = 'Approved');
UPDATE Sections SET EnrolledCount = EnrolledCount + @@ROWCOUNT WHERE Id = @section;

-- Agencies
DECLARE @h TABLE (N int PRIMARY KEY, Id uniqueidentifier, Name nvarchar(200), Address nvarchar(300), Head nvarchar(150), Title nvarchar(150), Tel nvarchar(50));
INSERT @h VALUES
 (1,'5EED0000-0000-4000-8002-000000000001','Sample Agency: City Hall MIS Office','Poblacion, Alaminos City, Pangasinan','Juan Reyes','City Administrator','0917 000 0001'),
 (2,'5EED0000-0000-4000-8002-000000000002','Sample Agency: Islands Computer Center','Barangay Lucap, Alaminos City, Pangasinan','Roberto Villanueva','General Manager','0917 000 0002'),
 (3,'5EED0000-0000-4000-8002-000000000003','Sample Agency: Western Pangasinan Web Studio','Barangay Palamis, Alaminos City, Pangasinan','Liza Fernandez','Owner','0917 000 0003');
INSERT HostEstablishments (Id, Name, Address, HeadName, HeadTitle, ContactNo, UpdatedAtUtc) SELECT Id, Name, Address, Head, Title, Tel, SYSUTCDATETIME() FROM @h;

-- One OJT per student
DECLARE @j TABLE (K char(1) PRIMARY KEY, Id uniqueidentifier);
INSERT @j SELECT K, NEWID() FROM @w WHERE K IN ('K','B','A','E','G','P');
DECLARE @hours int = (SELECT RequiredHours FROM OjtRequirements WHERE SemesterId = @term AND Program = 'ITP');
INSERT StudentOjts (Id, StudentRegistrationId, SemesterId, RequiredHours, Status, CompletedAtUtc, CompletedByUserId, FinalGrade, CreatedAtUtc)
SELECT j.Id, w.Id, @term, ISNULL(@hours, 0),
       CASE j.K WHEN 'G' THEN 'Completed' WHEN 'K' THEN 'InProgress' WHEN 'A' THEN 'InProgress' ELSE 'NotStarted' END,
       CASE j.K WHEN 'G' THEN '2026-12-03T02:00:00' END, CASE j.K WHEN 'G' THEN @head END, CASE j.K WHEN 'G' THEN '1.25' END, '2026-09-28T01:00:00'
  FROM @j j JOIN @w w ON w.K = j.K;

-- Placements: K in progress | B MOA waiting for its signature | A moved agencies | E details to confirm | P details returned | G finished
DECLARE @p TABLE (K char(1), No int, Id uniqueidentifier DEFAULT NEWID(), H int, Est varchar(20), Remarks nvarchar(200), Sent datetime2, St varchar(20),
                  Moa varchar(30), MoaNo varchar(20), Made datetime2, Rel datetime2, Signed date, StartOn date, EndOn date, PRIMARY KEY (K, No));
INSERT @p (K,No,H,Est,Remarks,Sent,St,Moa,MoaNo,Made,Rel,Signed,StartOn,EndOn) VALUES
 ('G',1,2,'Confirmed',NULL,'2026-09-28T02:00:00','Completed','Signed','MOA-2026-0001','2026-09-29T02:00:00','2026-09-30T02:00:00','2026-10-02','2026-10-05','2026-12-03'),
 ('A',1,3,'Confirmed',NULL,'2026-10-12T02:00:00','Terminated','Terminated','MOA-2026-0002','2026-10-13T02:00:00','2026-10-14T02:00:00','2026-10-16','2026-10-19','2026-11-06'),
 ('A',2,1,'Confirmed',NULL,'2026-11-09T02:00:00','Ready','Signed','MOA-2026-0003','2026-11-10T02:00:00','2026-11-11T02:00:00','2026-11-13','2026-11-16',NULL),
 ('K',1,1,'Confirmed',NULL,'2026-11-16T02:00:00','Ready','Signed','MOA-2026-0004','2026-11-17T02:00:00','2026-11-18T02:00:00','2026-11-20','2026-11-23',NULL),
 ('B',1,2,'Confirmed',NULL,'2026-12-10T02:00:00','Preparing','ReleasedAtAdminOffice','MOA-2026-0005','2026-12-14T02:00:00','2026-12-15T02:00:00',NULL,NULL,NULL),
 ('E',1,3,'Submitted',NULL,'2026-12-16T02:00:00','Preparing','None',NULL,NULL,NULL,NULL,NULL,NULL),
 ('P',1,2,'Returned','Please give the complete name and title of the agency head.','2026-12-14T02:00:00','Preparing','None',NULL,NULL,NULL,NULL,NULL,NULL);
INSERT OjtPlacements (Id, StudentOjtId, PlacementNo, HostEstablishmentId, SupervisorName, SupervisorContact, HteHeadName, HteHeadTitle, HteContactNo,
   EstablishmentStatus, EstablishmentRemarks, EstablishmentSubmittedAtUtc, Status, MarkedReadyByUserId, MarkedReadyAtUtc, StartDate, EndDate,
   MoaStatus, MoaNo, MoaHteName, MoaHteAddress, MoaHeadName, MoaHeadTitle, MoaGeneratedByUserId, MoaGeneratedAtUtc, MoaReleasedAtUtc, MoaSignedOn,
   TerminationReason, TerminationDetails, LastDutyDate, TerminatedByUserId, TerminatedAtUtc, CreatedAtUtc)
SELECT p.Id, j.Id, p.No, h.Id, 'Engr. Ana Lopez', '0917 000 0010', CASE p.K WHEN 'P' THEN 'Roberto' ELSE h.Head END, h.Title, h.Tel,
   p.Est, p.Remarks, p.Sent, p.St, CASE WHEN p.StartOn IS NOT NULL THEN @head END, CASE WHEN p.StartOn IS NOT NULL THEN DATEADD(hour, 8, CAST(p.Signed AS datetime2)) END, p.StartOn, p.EndOn,
   p.Moa, p.MoaNo, CASE WHEN p.MoaNo IS NOT NULL THEN h.Name END, CASE WHEN p.MoaNo IS NOT NULL THEN h.Address END,
   CASE WHEN p.MoaNo IS NOT NULL THEN h.Head END, CASE WHEN p.MoaNo IS NOT NULL THEN h.Title END, CASE WHEN p.MoaNo IS NOT NULL THEN @head END, p.Made, p.Rel, p.Signed,
   CASE p.St WHEN 'Terminated' THEN 'AgencyClosedOrStopped' END, CASE p.St WHEN 'Terminated' THEN 'The agency closed its Alaminos branch.' END,
   CASE p.St WHEN 'Terminated' THEN p.EndOn END, CASE p.St WHEN 'Terminated' THEN @head END, CASE p.St WHEN 'Terminated' THEN CAST('2026-11-07T02:00:00' AS datetime2) END, p.Sent
  FROM @p p JOIN @j j ON j.K = p.K JOIN @h h ON h.N = p.H;

-- Duty days, 8:02-12:00 and 1:00-5:10 PM Philippine time, skipping weekends and holidays.
DECLARE @d TABLE (Id uniqueidentifier DEFAULT NEWID(), K char(1), PlacementId uniqueidentifier, D date, St varchar(20));
WITH days AS (SELECT CAST('2026-10-05' AS date) D UNION ALL SELECT DATEADD(day, 1, D) FROM days WHERE D < '2026-12-17')
INSERT @d (K, PlacementId, D, St)
SELECT p.K, p.Id, d.D, CASE WHEN p.K = 'K' AND d.D >= '2026-12-16' THEN 'Submitted' WHEN p.K = 'K' AND d.D = '2026-12-14' THEN 'Returned' ELSE 'Approved' END
  FROM @p p JOIN days d ON d.D BETWEEN p.StartOn AND ISNULL(p.EndOn, CASE p.K WHEN 'A' THEN '2026-12-10' ELSE '2026-12-17' END)
 WHERE DATEDIFF(day, '1900-01-01', d.D) % 7 < 5 AND d.D NOT IN ('2026-11-02','2026-11-30','2026-12-08')
OPTION (MAXRECURSION 200);
INSERT DutyDays (Id, PlacementId, WorkDate, Status, SubmittedAtUtc, ApprovedMinutes, ReviewedByUserId, ReviewedAtUtc, Remarks, Activities, Reflection, JournalUpdatedAtUtc)
SELECT Id, PlacementId, D, St, DATEADD(hour, 10, CAST(D AS datetime2)), CASE St WHEN 'Approved' THEN 480 ELSE 0 END,
       CASE WHEN St <> 'Submitted' THEN @head END, CASE WHEN St <> 'Submitted' THEN DATEADD(hour, 26, CAST(D AS datetime2)) END,
       CASE St WHEN 'Returned' THEN 'Please describe your own part in the work in more detail.' END,
       CHOOSE(DAY(D) % 4 + 1, 'Encoded records and checked them against the paper files.', 'Set up two workstations and labelled the network cables.',
              'Helped staff with printer and login problems, and logged each request.', 'Updated pages of the office website and tested the forms.'),
       'Learned how the office handles its daily requests.', DATEADD(hour, 10, CAST(D AS datetime2)) FROM @d;
INSERT DtrPunches (Id, DutyDayId, TimeInUtc, TimeOutUtc, IsManual, ManualReason)
SELECT NEWID(), Id, DATEADD(minute, 2, CAST(D AS datetime2)), DATEADD(hour, 4, CAST(D AS datetime2)), 0, NULL FROM @d
UNION ALL SELECT NEWID(), Id, DATEADD(hour, 5, CAST(D AS datetime2)), DATEADD(minute, 550, CAST(D AS datetime2)),
       CASE WHEN K = 'K' AND D = '2026-12-17' THEN 1 ELSE 0 END, CASE WHEN K = 'K' AND D = '2026-12-17' THEN 'Power interruption; my coordinator can confirm.' END FROM @d;

-- The finished OJT is on the academic record, as the system itself would post it.
INSERT StudentSubjectRecords (Id, StudentRegistrationId, SubjectId, SemesterId, Verdict, Remarks, RecordedByUserId, RecordedAtUtc)
SELECT '5EED0000-0000-4000-8003-000000000001', w.Id, @subject, @term, 'Passed', 'OJT completed; final grade 1.25.', @head, '2026-12-03T02:00:00' FROM @w w WHERE K = 'G'
   AND NOT EXISTS (SELECT 1 FROM StudentSubjectRecords r WHERE r.StudentRegistrationId = w.Id AND r.SubjectId = @subject AND r.SemesterId = @term);

-- A resume
INSERT ResumeProfiles (Id, StudentRegistrationId, Objective, UpdatedAtUtc)
SELECT '5EED0000-0000-4000-8004-000000000001', Id, 'To apply my training in web development and networking during my on-the-job training.', SYSUTCDATETIME()
  FROM @w w WHERE K = 'K' AND NOT EXISTS (SELECT 1 FROM ResumeProfiles r WHERE r.StudentRegistrationId = w.Id);
IF @@ROWCOUNT = 1
 INSERT ResumeItems (Id, ResumeProfileId, Section, Title, Details, DateFrom, DateTo, SortOrder) VALUES
 (NEWID(),'5EED0000-0000-4000-8004-000000000001','Skill','Web development','HTML, CSS and JavaScript',NULL,NULL,1),
 (NEWID(),'5EED0000-0000-4000-8004-000000000001','Training','Sample seminar: Network basics','School seminar','2026-09-10','2026-09-10',2);

-- ------------------------------------------------------------------ clearance
DECLARE @c TABLE (K char(1) PRIMARY KEY, Id uniqueidentifier DEFAULT NEWID(), St varchar(20), Asked datetime2, Signed int);  -- Signed = offices already done
INSERT @c (K, St, Asked, Signed) VALUES ('G','FullyCleared','2026-12-04T01:00:00',5),('O','Open','2026-12-07T01:00:00',4),('B','Open','2026-12-09T01:00:00',1),
                                        ('K','Open','2026-12-10T01:00:00',0),('A','Open','2026-12-11T01:00:00',0),('E','Requested','2026-12-16T01:00:00',0),('P','Requested','2026-12-17T01:00:00',0);
INSERT Clearances (Id, StudentRegistrationId, PeriodId, Status, RequestedAtUtc, DecidedByUserId, DecidedAtUtc, CompletedAtUtc, CompletedByUserId, IsLate)
SELECT c.Id, w.Id, @period, c.St, c.Asked, CASE WHEN c.St <> 'Requested' THEN @head END, CASE WHEN c.St <> 'Requested' THEN DATEADD(hour, 3, c.Asked) END,
       CASE c.St WHEN 'FullyCleared' THEN DATEADD(hour, 124, c.Asked) END, CASE c.St WHEN 'FullyCleared' THEN @sa END, 0
  FROM @c c JOIN @w w ON w.K = c.K;

DECLARE @i TABLE (Id uniqueidentifier DEFAULT NEWID(), K char(1), N int, St varchar(20), At datetime2);
INSERT @i (K, N, St, At)
SELECT c.K, o.N, CASE WHEN o.N <= c.Signed THEN 'Signed' WHEN o.N = c.Signed + 1 THEN CASE c.K WHEN 'K' THEN 'OnHold' ELSE 'Waiting' END ELSE 'Locked' END,
       DATEADD(hour, 24 * o.N, c.Asked)
  FROM @c c CROSS JOIN @o o WHERE c.St <> 'Requested';
INSERT ClearanceItems (Id, ClearanceId, OfficeId, SignOrder, Status, SignedByUserId, SignedByName, SignedAtUtc)
SELECT i.Id, c.Id, o.OfficeId, i.N, i.St, CASE i.St WHEN 'Signed' THEN o.UserId END, CASE i.St WHEN 'Signed' THEN o.Who END, CASE i.St WHEN 'Signed' THEN DATEADD(hour, 4, i.At) END
  FROM @i i JOIN @c c ON c.K = i.K JOIN @o o ON o.N = i.N;

DECLARE @note nvarchar(400) = 'Unpaid laboratory fee of PHP 500. Pay at the Cashier and upload the official receipt.';
INSERT SigningRequests (Id, ItemId, OfficeId, PeriodId, QueueNo, Status, RequestedAtUtc, OpenedByUserId, OpenedByName, OpenedAtUtc, ClosedAtUtc, HoldMessage, HoldDueDate, HoldWrittenByUserId)
SELECT NEWID(), i.Id, o.OfficeId, @period, q.Base + ROW_NUMBER() OVER (PARTITION BY i.N ORDER BY i.At), i.St, i.At,
       CASE WHEN i.St <> 'Waiting' THEN o.UserId END, CASE WHEN i.St <> 'Waiting' THEN o.Who END,
       CASE WHEN i.St <> 'Waiting' THEN DATEADD(minute, 230, i.At) END, CASE WHEN i.St <> 'Waiting' THEN DATEADD(hour, 4, i.At) END,
       CASE i.St WHEN 'OnHold' THEN @note END, CASE i.St WHEN 'OnHold' THEN CAST('2027-01-05' AS date) END, CASE i.St WHEN 'OnHold' THEN o.UserId END
  FROM @i i JOIN @o o ON o.N = i.N
  CROSS APPLY (SELECT ISNULL(MAX(r.QueueNo), 0) Base FROM SigningRequests r WHERE r.OfficeId = o.OfficeId AND r.PeriodId = @period) q
 WHERE i.St <> 'Locked';

INSERT ClearanceCertificates (Id, ClearanceId, ReferenceNo, IssuedAtUtc)
SELECT NEWID(), Id, 'CLR-2026-SAMPLE2', DATEADD(hour, 124, Asked) FROM @c WHERE K = 'G';

-- Deficiencies: a held one, a missing paper, one covered by a promissory note, and the system's own "OJT incomplete".
INSERT Deficiencies (Id, StudentRegistrationId, OfficeId, SemesterId, Category, Details, Amount, DueDate, HowToSettle, Status, Source, CreatedByUserId, CreatedAtUtc, ResolvedByUserId, ResolvedAtUtc)
SELECT x.Id, w.Id, o.OfficeId, @term, x.Cat, x.Det, x.Amt, x.Due, x.How, x.St, x.Src, o.UserId, x.At, CASE x.St WHEN 'PromissoryNote' THEN o.UserId END, CASE x.St WHEN 'PromissoryNote' THEN x.At END
  FROM (VALUES
   (CAST('5EED0000-0000-4000-8005-000000000001' AS uniqueidentifier),'K',1,'Hold note',@note,CAST(NULL AS decimal(18,2)),CAST('2027-01-05' AS date),'Submit or accomplish what is listed, then bring proof to the Cashier.','Open','Hold',CAST('2026-12-11T05:00:00' AS datetime2)),
   ('5EED0000-0000-4000-8005-000000000002','K',3,'Missing Form 138','Submit the original Form 138 (report card) from your senior high school.',NULL,'2027-01-06','Bring it to the Registrar window, 8 AM to 5 PM.','Open','Manual','2026-12-03T02:00:00'),
   ('5EED0000-0000-4000-8005-000000000003','B',1,'Unpaid balance','Remaining tuition balance for the First Semester.',1500.00,'2026-12-18','Pay at the Cashier or ask for a promissory note.','PromissoryNote','Manual','2026-12-09T06:00:00')
  ) x (Id, K, N, Cat, Det, Amt, Due, How, St, Src, At) JOIN @w w ON w.K = x.K JOIN @o o ON o.N = x.N;
INSERT PromissoryNotes (Id, DeficiencyId, Amount, DueDate, ApprovedByUserId, ApprovedByName, CreatedAtUtc)
SELECT NEWID(), '5EED0000-0000-4000-8005-000000000003', 1500.00, '2027-01-29', UserId, Who, '2026-12-10T02:00:00' FROM @o WHERE N = 1;
INSERT Deficiencies (Id, StudentRegistrationId, OfficeId, SemesterId, Category, Details, HowToSettle, Status, Source, CreatedByUserId, CreatedAtUtc)
SELECT NEWID(), w.Id, o.OfficeId, @term, 'OJT incomplete', CONCAT('OJT incomplete: ', t.H, ' of ', @hours, ' hours approved, ', @hours - t.H, ' hours remaining.'),
       'Resolved automatically when the Academic Head marks your OJT Completed.', 'Open', 'Ojt', @head, DATEADD(hour, 3, c.Asked)
  FROM @c c JOIN @w w ON w.K = c.K JOIN @o o ON o.N = 4
  CROSS APPLY (SELECT COUNT(*) * 8 H FROM @d d WHERE d.K = c.K AND d.St = 'Approved') t
 WHERE c.K IN ('K','B','A');

INSERT ClearanceNoteTemplates (Id, OfficeId, Title, Message, CreatedByUserId, CreatedAtUtc)
SELECT CASE N WHEN 1 THEN '5EED0000-0000-4000-8006-000000000001' ELSE '5EED0000-0000-4000-8006-000000000002' END, OfficeId,
       CASE N WHEN 1 THEN 'Unpaid balance' ELSE 'Missing Form 138' END,
       CASE N WHEN 1 THEN 'You have an unpaid balance. Please settle it at the Cashier and upload the official receipt.'
              ELSE 'Your original Form 138 is not on file. Please bring it to the Registrar.' END, UserId, SYSUTCDATETIME() FROM @o WHERE N IN (1, 3);
COMMIT;

SELECT r.StudentNumber, r.FirstName + ' ' + r.LastName AS Student, ISNULL(o.Status, '-') AS OJT,
       ISNULL((SELECT SUM(d.ApprovedMinutes) / 60 FROM OjtPlacements p JOIN DutyDays d ON d.PlacementId = p.Id WHERE p.StudentOjtId = o.Id), 0) AS Hours,
       c.Status AS Clearance, ISNULL((SELECT TOP 1 f.Name + ': ' + i.Status FROM ClearanceItems i JOIN ClearanceOffices f ON f.Id = i.OfficeId
              WHERE i.ClearanceId = c.Id AND i.Status NOT IN ('Signed','Waived') ORDER BY i.SignOrder), '-') AS NowAt
  FROM @w w JOIN StudentRegistrations r ON r.Id = w.Id LEFT JOIN StudentOjts o ON o.StudentRegistrationId = r.Id AND o.SemesterId = @term
  LEFT JOIN Clearances c ON c.StudentRegistrationId = r.Id AND c.PeriodId = @period ORDER BY r.StudentNumber;
