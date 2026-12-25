using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Clearance;

namespace SENGENSystem.Server.Common.Persistence
{
    /// <summary>
    /// EF configuration for the OJT Monitoring and Student Clearance subsystems, kept apart from the
    /// core model in <see cref="AppDbContext"/> so the two subsystems read as one unit. Keys and
    /// constraints follow the spec's data requirements (unique pairs, one live row per parent).
    /// </summary>
    internal static class OjtClearanceModel
    {
        public static void ConfigureOjtAndClearance(this ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<StoredFile>(file =>
            {
                file.Property(f => f.FileName).HasMaxLength(200).IsRequired();
                file.Property(f => f.ContentType).HasMaxLength(40).IsRequired();
                file.Property(f => f.Content).IsRequired();
            });

            modelBuilder.Entity<RoleFunctionRule>(r =>
            {
                r.Property(x => x.Function).HasMaxLength(60).IsRequired();
                r.Property(x => x.Role).HasConversion<string>().HasMaxLength(30);
                r.HasIndex(x => new { x.Function, x.Role }).IsUnique();
            });
            modelBuilder.Entity<FileBackup>(b =>
            {
                b.Property(x => x.Name).HasMaxLength(60).IsRequired();
                b.HasIndex(x => x.Name).IsUnique();
                b.Property(x => x.Status).HasConversion<string>().HasMaxLength(15);
                b.Property(x => x.CreatedByName).HasMaxLength(200);
                b.Property(x => x.DownloadedByName).HasMaxLength(200);
            });
            modelBuilder.Entity<FileBackupItem>(i =>
            {
                i.Property(x => x.Path).HasMaxLength(300).IsRequired();
                i.Property(x => x.StudentNumber).HasMaxLength(40).IsRequired();
                i.Property(x => x.StudentName).HasMaxLength(250).IsRequired();
                i.Property(x => x.Program).HasMaxLength(20);
                i.Property(x => x.Section).HasMaxLength(20);
                i.Property(x => x.Term).HasMaxLength(120);
                i.Property(x => x.Kind).HasMaxLength(40);
                i.HasOne(x => x.Backup).WithMany(b => b.Items).HasForeignKey(x => x.BackupId).OnDelete(DeleteBehavior.Cascade);
                // A file is in one backup only, so it can never be removed by one while another still waits.
                i.HasIndex(x => x.FileId).IsUnique();
            });

            // ---------------- OJT Monitoring ----------------

            modelBuilder.Entity<Subject>().Property(s => s.IsInternship).HasDefaultValue(false);

            modelBuilder.Entity<OjtNoteTemplate>(n =>
            {
                n.Property(x => x.Use).HasMaxLength(20).IsRequired();
                n.Property(x => x.Title).HasMaxLength(100).IsRequired();
                n.Property(x => x.Message).HasMaxLength(2000).IsRequired();
                n.HasIndex(x => new { x.Use, x.Title }).IsUnique();
            });
            modelBuilder.Entity<OjtCoordinator>(c =>
            {
                c.Property(x => x.Program).HasConversion<string>().HasMaxLength(10);
                c.HasIndex(x => new { x.UserId, x.Program }).IsUnique();
                c.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<OjtRequirement>(req =>
            {
                req.Property(r => r.Program).HasConversion<string>().HasMaxLength(10);
                req.HasIndex(r => new { r.Program, r.SemesterId }).IsUnique();
                req.HasOne(r => r.Semester).WithMany().HasForeignKey(r => r.SemesterId)
                    .OnDelete(DeleteBehavior.Restrict);
                req.ToTable(t => t.HasCheckConstraint("CK_OjtRequirements_Hours",
                    "[RequiredHours] > 0 AND [MaxHoursPerDay] > 0 AND [MaxHoursPerDay] <= 24"));
            });

            modelBuilder.Entity<OjtTemplate>(template =>
            {
                template.Property(t => t.Kind).HasMaxLength(20).IsRequired();
                template.HasIndex(t => t.Kind).IsUnique();
                template.Property(t => t.Text).HasMaxLength(OjtTemplate.MaxTextLength).IsRequired();
            });

            modelBuilder.Entity<OjtPaperDetails>(d =>
            {
                d.ToTable(t => t.HasCheckConstraint("CK_OjtPaperDetails_Singleton", $"[Id] = {OjtPaperDetails.SingletonId}"));
                d.Property(x => x.Id).ValueGeneratedNever();
                d.Property(x => x.SchoolAddress).HasMaxLength(300);
                d.Property(x => x.SigningPlace).HasMaxLength(150);
                d.Property(x => x.SchoolAdministrator).HasMaxLength(150);
                d.Property(x => x.AcademicHead).HasMaxLength(150);
                d.Property(x => x.ProgramHeadItp).HasMaxLength(150);
                d.Property(x => x.ProgramHeadHrs).HasMaxLength(150);
                d.Property(x => x.ProgramHeadHra).HasMaxLength(150);
                d.Property(x => x.ContactNumber).HasMaxLength(60);
                d.Property(x => x.Email).HasMaxLength(150);
            });

            modelBuilder.Entity<StudentOjt>(ojt =>
            {
                ojt.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
                ojt.Property(o => o.FinalGrade).HasMaxLength(10);
                ojt.HasIndex(o => new { o.StudentRegistrationId, o.SemesterId }).IsUnique();
                ojt.HasOne(o => o.StudentRegistration).WithMany().HasForeignKey(o => o.StudentRegistrationId)
                    .OnDelete(DeleteBehavior.Restrict);
                ojt.HasOne(o => o.Semester).WithMany().HasForeignKey(o => o.SemesterId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<HostEstablishment>(hte =>
            {
                hte.Property(h => h.Name).HasMaxLength(200).IsRequired();
                hte.Property(h => h.Address).HasMaxLength(300).IsRequired();
                hte.Property(h => h.HeadName).HasMaxLength(150).IsRequired();
                hte.Property(h => h.HeadTitle).HasMaxLength(100).IsRequired();
                hte.Property(h => h.ContactNo).HasMaxLength(40).IsRequired();
                hte.HasIndex(h => new { h.Name, h.Address }).IsUnique();
            });

            modelBuilder.Entity<OjtPlacement>(p =>
            {
                p.Property(x => x.SupervisorName).HasMaxLength(150);
                p.Property(x => x.SupervisorContact).HasMaxLength(40);
                p.Property(x => x.HteHeadName).HasMaxLength(150);
                p.Property(x => x.HteHeadTitle).HasMaxLength(100);
                p.Property(x => x.HteContactNo).HasMaxLength(40);
                p.Property(x => x.EstablishmentStatus).HasConversion<string>().HasMaxLength(20);
                p.Property(x => x.EstablishmentRemarks).HasMaxLength(1000);
                p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
                p.Property(x => x.MoaStatus).HasConversion<string>().HasMaxLength(30);
                p.Property(x => x.MoaNo).HasMaxLength(30);
                p.Property(x => x.MoaRemarks).HasMaxLength(500);
                p.Property(x => x.MoaTermsAcceptedByName).HasMaxLength(200);
                p.Property(x => x.MoaHteName).HasMaxLength(200);
                p.Property(x => x.MoaHteAddress).HasMaxLength(300);
                p.Property(x => x.MoaHeadName).HasMaxLength(150);
                p.Property(x => x.MoaHeadTitle).HasMaxLength(100);
                p.Property(x => x.MoaSchoolAddress).HasMaxLength(300);
                p.Property(x => x.MoaSigningPlace).HasMaxLength(150);
                p.Property(x => x.MoaSchoolAdministrator).HasMaxLength(150);
                p.Property(x => x.MoaAcademicHead).HasMaxLength(150);
                p.Property(x => x.TerminationRequestReason).HasMaxLength(1000);
                p.Property(x => x.TerminationRequestRemarks).HasMaxLength(1000);
                p.Property(x => x.TerminationReason).HasConversion<string>().HasMaxLength(30);
                p.Property(x => x.TerminationDetails).HasMaxLength(2000);
                p.HasIndex(x => new { x.StudentOjtId, x.PlacementNo }).IsUnique();
                // One live agency per student OJT (BR-O10).
                p.HasIndex(x => x.StudentOjtId).IsUnique().HasDatabaseName("IX_OjtPlacements_OneLive")
                    .HasFilter("[Status] IN ('Preparing','Ready')");
                p.HasIndex(x => x.MoaNo).IsUnique().HasFilter("[MoaNo] IS NOT NULL");
                p.HasOne(x => x.StudentOjt).WithMany(o => o.Placements).HasForeignKey(x => x.StudentOjtId)
                    .OnDelete(DeleteBehavior.Cascade);
                p.HasOne(x => x.HostEstablishment).WithMany().HasForeignKey(x => x.HostEstablishmentId)
                    .OnDelete(DeleteBehavior.Restrict);
                p.ToTable(t => t.HasCheckConstraint("CK_OjtPlacements_LastDuty",
                    "[LastDutyDate] IS NULL OR [StartDate] IS NULL OR [LastDutyDate] >= [StartDate]"));
            });

            modelBuilder.Entity<OjtDutyHour>(h =>
            {
                h.Property(x => x.Day).HasConversion<string>().HasMaxLength(10);
                h.HasIndex(x => new { x.PlacementId, x.Day }).IsUnique();
                h.HasOne(x => x.Placement).WithMany(p => p.DutyHours).HasForeignKey(x => x.PlacementId)
                    .OnDelete(DeleteBehavior.Cascade);
                h.ToTable(t => t.HasCheckConstraint("CK_OjtDutyHours_Minutes",
                    "[StartMinutes] BETWEEN 0 AND 1439 AND [EndMinutes] BETWEEN 0 AND 1439"));
            });

            modelBuilder.Entity<OjtDocument>(d =>
            {
                d.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
                d.Property(x => x.CoverMonth).HasMaxLength(7);
                d.Property(x => x.Remarks).HasMaxLength(500);
                d.HasOne(x => x.Placement).WithMany(p => p.Documents).HasForeignKey(x => x.PlacementId)
                    .OnDelete(DeleteBehavior.Cascade);
                d.HasIndex(x => new { x.PlacementId, x.Type });
            });

            modelBuilder.Entity<DutyDay>(day =>
            {
                day.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
                day.Property(d => d.Remarks).HasMaxLength(1000);
                day.Property(d => d.Activities).HasMaxLength(4000);
                day.Property(d => d.Reflection).HasMaxLength(4000);
                day.HasIndex(d => new { d.PlacementId, d.WorkDate }).IsUnique();
                day.HasIndex(d => d.Status);
                day.HasOne(d => d.Placement).WithMany(p => p.DutyDays).HasForeignKey(d => d.PlacementId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<DtrPunch>(punch =>
            {
                punch.Property(p => p.ManualReason).HasMaxLength(300);
                // One open time in per day, so a double click can never start two.
                punch.HasIndex(p => p.DutyDayId, "IX_DtrPunches_OneOpen").IsUnique().HasFilter("[TimeOutUtc] IS NULL");
                punch.HasIndex(p => p.DutyDayId);
                punch.HasOne(p => p.DutyDay).WithMany(d => d.Punches).HasForeignKey(p => p.DutyDayId)
                    .OnDelete(DeleteBehavior.Cascade);
                punch.ToTable(t =>
                {
                    t.HasCheckConstraint("CK_DtrPunches_Order", "[TimeOutUtc] IS NULL OR [TimeOutUtc] > [TimeInUtc]");
                    t.HasCheckConstraint("CK_DtrPunches_ManualReason", "[IsManual] = 0 OR [ManualReason] IS NOT NULL");
                });
            });

            modelBuilder.Entity<DtrLogEntry>(log =>
            {
                log.Property(e => e.Action).HasConversion<string>().HasMaxLength(30);
                log.Property(e => e.Reason).HasMaxLength(300);
                log.HasIndex(e => new { e.PlacementId, e.WorkDate });
                log.HasOne(e => e.Placement).WithMany().HasForeignKey(e => e.PlacementId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<JournalImage>(img =>
            {
                img.Property(i => i.Caption).HasMaxLength(300);
                img.HasOne(i => i.DutyDay).WithMany(d => d.Images).HasForeignKey(i => i.DutyDayId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ResumeProfile>(resume =>
            {
                resume.Property(r => r.Objective).HasMaxLength(1000);
                resume.Property(r => r.TertiaryYears).HasMaxLength(40);
                resume.Property(r => r.SeniorHighStrand).HasMaxLength(150);
                resume.Property(r => r.SeniorHighSchool).HasMaxLength(200);
                resume.Property(r => r.SeniorHighAddress).HasMaxLength(300);
                resume.Property(r => r.SeniorHighYears).HasMaxLength(40);
                resume.Property(r => r.JuniorHighSchool).HasMaxLength(200);
                resume.Property(r => r.JuniorHighAddress).HasMaxLength(300);
                resume.Property(r => r.JuniorHighYears).HasMaxLength(40);
                resume.Property(r => r.Religion).HasMaxLength(80);
                resume.Property(r => r.Weight).HasMaxLength(30);
                resume.Property(r => r.Height).HasMaxLength(30);
                resume.HasIndex(r => r.StudentRegistrationId).IsUnique();
                resume.HasOne(r => r.StudentRegistration).WithMany().HasForeignKey(r => r.StudentRegistrationId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ResumeItem>(item =>
            {
                item.Property(i => i.Section).HasConversion<string>().HasMaxLength(20);
                item.Property(i => i.Title).HasMaxLength(200).IsRequired();
                item.Property(i => i.Details).HasMaxLength(1000);
                item.HasOne(i => i.ResumeProfile).WithMany(r => r.Items).HasForeignKey(i => i.ResumeProfileId)
                    .OnDelete(DeleteBehavior.Cascade);
                item.ToTable(t => t.HasCheckConstraint("CK_ResumeItems_Dates",
                    "[DateTo] IS NULL OR [DateFrom] IS NULL OR [DateTo] >= [DateFrom]"));
            });

            // ---------------- Student Clearance ----------------

            modelBuilder.Entity<ClearanceOffice>(office =>
            {
                office.Property(o => o.Name).HasMaxLength(100).IsRequired();
                office.Property(o => o.Kind).HasConversion<string>().HasMaxLength(20);
                office.Property(o => o.Location).HasMaxLength(ClearanceSetupEndpoints.WhereMaxLength);
                office.Property(o => o.OfficeHours).HasMaxLength(ClearanceSetupEndpoints.WhereMaxLength);
                office.HasIndex(o => o.Name).IsUnique();
            });

            modelBuilder.Entity<ClearanceType>(type =>
            {
                type.Property(t => t.Name).HasMaxLength(100).IsRequired();
                type.HasIndex(t => t.Name).IsUnique();
                type.HasData(new ClearanceType { Id = ClearanceType.DefaultId, Name = "Semester clearance" });
            });

            modelBuilder.Entity<ClearanceTypeOffice>(link =>
            {
                link.HasKey(l => new { l.ClearanceTypeId, l.OfficeId });
                link.HasOne(l => l.ClearanceType).WithMany(t => t.Offices).HasForeignKey(l => l.ClearanceTypeId)
                    .OnDelete(DeleteBehavior.Cascade);
                link.HasOne(l => l.Office).WithMany().HasForeignKey(l => l.OfficeId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ClearanceSignatory>(sig =>
            {
                sig.HasOne(s => s.Office).WithMany().HasForeignKey(s => s.OfficeId).OnDelete(DeleteBehavior.Cascade);
                sig.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
                sig.ToTable(t => t.HasCheckConstraint("CK_ClearanceSignatories_Dates",
                    "[ValidTo] IS NULL OR [ValidFrom] IS NULL OR [ValidTo] >= [ValidFrom]"));
            });

            modelBuilder.Entity<ClearancePeriod>(period =>
            {
                period.HasIndex(p => new { p.SemesterId, p.ClearanceTypeId }).IsUnique();
                period.HasOne(p => p.ClearanceType).WithMany().HasForeignKey(p => p.ClearanceTypeId)
                    .OnDelete(DeleteBehavior.Restrict);
                period.HasOne(p => p.Semester).WithMany().HasForeignKey(p => p.SemesterId)
                    .OnDelete(DeleteBehavior.Restrict);
                period.ToTable(t => t.HasCheckConstraint("CK_ClearancePeriods_Dates", "[CloseDate] >= [OpenDate]"));
            });

            modelBuilder.Entity<Clearance>(c =>
            {
                c.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
                c.Property(x => x.DeclineReason).HasMaxLength(1000);
                c.HasIndex(x => new { x.StudentRegistrationId, x.PeriodId }).IsUnique();
                c.HasIndex(x => x.Status);
                c.HasOne(x => x.StudentRegistration).WithMany().HasForeignKey(x => x.StudentRegistrationId)
                    .OnDelete(DeleteBehavior.Restrict);
                c.HasOne(x => x.Period).WithMany().HasForeignKey(x => x.PeriodId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClearanceItem>(item =>
            {
                item.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
                item.Property(i => i.SignedByName).HasMaxLength(201);
                item.Property(i => i.WaiveReason).HasMaxLength(1000);
                item.HasIndex(i => new { i.ClearanceId, i.OfficeId }).IsUnique();
                item.HasOne(i => i.Clearance).WithMany(c => c.Items).HasForeignKey(i => i.ClearanceId)
                    .OnDelete(DeleteBehavior.Cascade);
                item.HasOne(i => i.Office).WithMany().HasForeignKey(i => i.OfficeId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<SigningRequest>(req =>
            {
                // Checked on every save, so two signatories can never take or sign the same request (CLR-25).
                req.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
                req.Property(r => r.OpenedByUserId).IsConcurrencyToken();
                req.Property(r => r.OpenedByName).HasMaxLength(201);
                req.Property(r => r.HoldMessage).HasMaxLength(2000);
                req.HasIndex(r => new { r.OfficeId, r.PeriodId, r.QueueNo }).IsUnique();
                // One open request per item: a student cannot hold two places in the same queue.
                req.HasIndex(r => r.ItemId).IsUnique().HasDatabaseName("IX_SigningRequests_OneOpen")
                    .HasFilter("[Status] IN ('Waiting','BeingChecked')");
                req.HasOne(r => r.Item).WithMany(i => i.Requests).HasForeignKey(r => r.ItemId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Deficiency>(d =>
            {
                d.Property(x => x.Category).HasMaxLength(100).IsRequired();
                d.Property(x => x.Details).HasMaxLength(2000).IsRequired();
                d.Property(x => x.Amount).HasPrecision(12, 2);
                d.Property(x => x.HowToSettle).HasMaxLength(1000);
                d.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
                d.Property(x => x.Source).HasConversion<string>().HasMaxLength(10);
                d.Property(x => x.ProofNote).HasMaxLength(1000);
                d.Property(x => x.ReviewRemarks).HasMaxLength(1000);
                d.HasIndex(x => new { x.StudentRegistrationId, x.SemesterId, x.OfficeId });
                d.HasOne(x => x.StudentRegistration).WithMany().HasForeignKey(x => x.StudentRegistrationId)
                    .OnDelete(DeleteBehavior.Restrict);
                d.HasOne(x => x.Office).WithMany().HasForeignKey(x => x.OfficeId)
                    .OnDelete(DeleteBehavior.Restrict);
                d.ToTable(t => t.HasCheckConstraint("CK_Deficiencies_Amount", "[Amount] IS NULL OR [Amount] >= 0"));
            });

            modelBuilder.Entity<PromissoryNote>(note =>
            {
                note.Property(n => n.Amount).HasPrecision(12, 2);
                note.Property(n => n.ApprovedByName).HasMaxLength(201);
                note.HasOne(n => n.Deficiency).WithMany().HasForeignKey(n => n.DeficiencyId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ClearanceCertificate>(cert =>
            {
                cert.Property(c => c.ReferenceNo).HasMaxLength(30).IsRequired();
                cert.Property(c => c.RevokeReason).HasMaxLength(1000);
                cert.HasIndex(c => c.ReferenceNo).IsUnique();
                cert.HasIndex(c => c.ClearanceId).IsUnique();
                cert.HasOne(c => c.Clearance).WithMany().HasForeignKey(c => c.ClearanceId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ClearanceOverride>(o =>
            {
                o.Property(x => x.Reason).HasMaxLength(500).IsRequired();
                o.Property(x => x.GrantedByName).HasMaxLength(200);
                o.HasIndex(x => new { x.SemesterId, x.StudentRegistrationId }).IsUnique();
                o.HasOne(x => x.StudentRegistration).WithMany().HasForeignKey(x => x.StudentRegistrationId).OnDelete(DeleteBehavior.Cascade);
                o.HasOne<Semester>().WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClearanceNoteTemplate>(t =>
            {
                t.Property(x => x.Title).HasMaxLength(100).IsRequired();
                t.Property(x => x.Message).HasMaxLength(2000).IsRequired();
                t.Property(x => x.Use).HasConversion<string>().HasMaxLength(20);
                t.HasIndex(x => x.OfficeId);
            });
        }
    }
}
