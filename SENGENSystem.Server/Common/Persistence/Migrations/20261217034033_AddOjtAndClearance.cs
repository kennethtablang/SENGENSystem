using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOjtAndClearance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsInternship",
                table: "Subjects",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Start from the obvious: a subject already titled as an internship / OJT / practicum is
            // the program's OJT subject. The Academic Head adjusts the flags on the OJT setup page.
            migrationBuilder.Sql(
                "UPDATE [Subjects] SET [IsInternship] = 1 " +
                "WHERE [Title] LIKE '%internship%' OR [Title] LIKE '%practicum%' " +
                "OR [Title] LIKE '%on-the-job%' OR [Title] LIKE '%on the job%' OR [Code] LIKE '%OJT%';");

            migrationBuilder.CreateTable(
                name: "ClearanceNoteTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfficeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceNoteTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ClearanceOffices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SignOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceOffices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ClearancePeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SemesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OpenDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CloseDate = table.Column<DateOnly>(type: "date", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearancePeriods", x => x.Id);
                    table.CheckConstraint("CK_ClearancePeriods_Dates", "[CloseDate] >= [OpenDate]");
                    table.ForeignKey(
                        name: "FK_ClearancePeriods_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HostEstablishments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    HeadName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    HeadTitle = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ContactNo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HostEstablishments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OjtRequirements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Program = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    SemesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequiredHours = table.Column<int>(type: "int", nullable: false),
                    MaxHoursPerDay = table.Column<int>(type: "int", nullable: false),
                    SetByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OjtRequirements", x => x.Id);
                    table.CheckConstraint("CK_OjtRequirements_Hours", "[RequiredHours] > 0 AND [MaxHoursPerDay] > 0 AND [MaxHoursPerDay] <= 24");
                    table.ForeignKey(
                        name: "FK_OjtRequirements_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ResumeProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Objective = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResumeProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResumeProfiles_StudentRegistrations_StudentRegistrationId",
                        column: x => x.StudentRegistrationId,
                        principalTable: "StudentRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StoredFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsSensitive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredFiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StudentOjts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SemesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequiredHours = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FinalGrade = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentOjts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentOjts_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentOjts_StudentRegistrations_StudentRegistrationId",
                        column: x => x.StudentRegistrationId,
                        principalTable: "StudentRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClearanceSignatories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfficeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    IsSubstitute = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceSignatories", x => x.Id);
                    table.CheckConstraint("CK_ClearanceSignatories_Dates", "[ValidTo] IS NULL OR [ValidFrom] IS NULL OR [ValidTo] >= [ValidFrom]");
                    table.ForeignKey(
                        name: "FK_ClearanceSignatories_ClearanceOffices_OfficeId",
                        column: x => x.OfficeId,
                        principalTable: "ClearanceOffices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ClearanceSignatories_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Deficiencies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfficeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SemesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Details = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    HowToSettle = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ProofFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProofNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ProofSubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewRemarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Deficiencies", x => x.Id);
                    table.CheckConstraint("CK_Deficiencies_Amount", "[Amount] IS NULL OR [Amount] >= 0");
                    table.ForeignKey(
                        name: "FK_Deficiencies_ClearanceOffices_OfficeId",
                        column: x => x.OfficeId,
                        principalTable: "ClearanceOffices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Deficiencies_StudentRegistrations_StudentRegistrationId",
                        column: x => x.StudentRegistrationId,
                        principalTable: "StudentRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Clearances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeclineReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsLate = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clearances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Clearances_ClearancePeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "ClearancePeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clearances_StudentRegistrations_StudentRegistrationId",
                        column: x => x.StudentRegistrationId,
                        principalTable: "StudentRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ResumeItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResumeProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Section = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Details = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DateFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    DateTo = table.Column<DateOnly>(type: "date", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResumeItems", x => x.Id);
                    table.CheckConstraint("CK_ResumeItems_Dates", "[DateTo] IS NULL OR [DateFrom] IS NULL OR [DateTo] >= [DateFrom]");
                    table.ForeignKey(
                        name: "FK_ResumeItems_ResumeProfiles_ResumeProfileId",
                        column: x => x.ResumeProfileId,
                        principalTable: "ResumeProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OjtPlacements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentOjtId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlacementNo = table.Column<int>(type: "int", nullable: false),
                    HostEstablishmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupervisorName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    SupervisorContact = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    EstablishmentStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    EstablishmentRemarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    EstablishmentSubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MarkedReadyByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MarkedReadyAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    MoaStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    MoaNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    MoaHteName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    MoaHteAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    MoaHeadName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    MoaHeadTitle = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    MoaGeneratedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MoaGeneratedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MoaReleasedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MoaSignedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    MoaSignedFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TerminationRequestReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    TerminationRequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TerminationRequestRemarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    TerminationReason = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    TerminationDetails = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    LastDutyDate = table.Column<DateOnly>(type: "date", nullable: true),
                    TerminatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TerminatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TerminationFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OjtPlacements", x => x.Id);
                    table.CheckConstraint("CK_OjtPlacements_LastDuty", "[LastDutyDate] IS NULL OR [StartDate] IS NULL OR [LastDutyDate] >= [StartDate]");
                    table.ForeignKey(
                        name: "FK_OjtPlacements_HostEstablishments_HostEstablishmentId",
                        column: x => x.HostEstablishmentId,
                        principalTable: "HostEstablishments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OjtPlacements_StudentOjts_StudentOjtId",
                        column: x => x.StudentOjtId,
                        principalTable: "StudentOjts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PromissoryNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeficiencyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedByName = table.Column<string>(type: "nvarchar(201)", maxLength: 201, nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromissoryNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromissoryNotes_Deficiencies_DeficiencyId",
                        column: x => x.DeficiencyId,
                        principalTable: "Deficiencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ClearanceCertificates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClearanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferenceNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokeReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RevokedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceCertificates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClearanceCertificates_Clearances_ClearanceId",
                        column: x => x.ClearanceId,
                        principalTable: "Clearances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ClearanceItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClearanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfficeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SignOrder = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SignedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SignedByName = table.Column<string>(type: "nvarchar(201)", maxLength: 201, nullable: true),
                    SignedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WaiveReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    WaivedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClearanceItems_ClearanceOffices_OfficeId",
                        column: x => x.OfficeId,
                        principalTable: "ClearanceOffices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClearanceItems_Clearances_ClearanceId",
                        column: x => x.ClearanceId,
                        principalTable: "Clearances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DutyDays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedMinutes = table.Column<int>(type: "int", nullable: false),
                    ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Activities = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Reflection = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    JournalUpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DutyDays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DutyDays_OjtPlacements_PlacementId",
                        column: x => x.PlacementId,
                        principalTable: "OjtPlacements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OjtDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    CoverMonth = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: true),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OjtDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OjtDocuments_OjtPlacements_PlacementId",
                        column: x => x.PlacementId,
                        principalTable: "OjtPlacements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SigningRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfficeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QueueNo = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OpenedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OpenedByName = table.Column<string>(type: "nvarchar(201)", maxLength: 201, nullable: true),
                    OpenedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HoldMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    HoldDueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    HoldWrittenByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    HoldEmailId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SigningRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SigningRequests_ClearanceItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "ClearanceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DtrPunches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DutyDayId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TimeInUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TimeOutUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsManual = table.Column<bool>(type: "bit", nullable: false),
                    ManualReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DtrPunches", x => x.Id);
                    table.CheckConstraint("CK_DtrPunches_ManualReason", "[IsManual] = 0 OR [ManualReason] IS NOT NULL");
                    table.CheckConstraint("CK_DtrPunches_Order", "[TimeOutUtc] IS NULL OR [TimeOutUtc] > [TimeInUtc]");
                    table.ForeignKey(
                        name: "FK_DtrPunches_DutyDays_DutyDayId",
                        column: x => x.DutyDayId,
                        principalTable: "DutyDays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "JournalImages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DutyDayId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Caption = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalImages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JournalImages_DutyDays_DutyDayId",
                        column: x => x.DutyDayId,
                        principalTable: "DutyDays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceCertificates_ClearanceId",
                table: "ClearanceCertificates",
                column: "ClearanceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceCertificates_ReferenceNo",
                table: "ClearanceCertificates",
                column: "ReferenceNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceItems_ClearanceId_OfficeId",
                table: "ClearanceItems",
                columns: new[] { "ClearanceId", "OfficeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceItems_OfficeId",
                table: "ClearanceItems",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceNoteTemplates_OfficeId",
                table: "ClearanceNoteTemplates",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceOffices_Name",
                table: "ClearanceOffices",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClearancePeriods_SemesterId",
                table: "ClearancePeriods",
                column: "SemesterId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clearances_PeriodId",
                table: "Clearances",
                column: "PeriodId");

            migrationBuilder.CreateIndex(
                name: "IX_Clearances_Status",
                table: "Clearances",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Clearances_StudentRegistrationId_PeriodId",
                table: "Clearances",
                columns: new[] { "StudentRegistrationId", "PeriodId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceSignatories_OfficeId",
                table: "ClearanceSignatories",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceSignatories_UserId",
                table: "ClearanceSignatories",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Deficiencies_OfficeId",
                table: "Deficiencies",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_Deficiencies_StudentRegistrationId_SemesterId_OfficeId",
                table: "Deficiencies",
                columns: new[] { "StudentRegistrationId", "SemesterId", "OfficeId" });

            migrationBuilder.CreateIndex(
                name: "IX_DtrPunches_DutyDayId",
                table: "DtrPunches",
                column: "DutyDayId");

            migrationBuilder.CreateIndex(
                name: "IX_DutyDays_PlacementId_WorkDate",
                table: "DutyDays",
                columns: new[] { "PlacementId", "WorkDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DutyDays_Status",
                table: "DutyDays",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_HostEstablishments_Name_Address",
                table: "HostEstablishments",
                columns: new[] { "Name", "Address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JournalImages_DutyDayId",
                table: "JournalImages",
                column: "DutyDayId");

            migrationBuilder.CreateIndex(
                name: "IX_OjtDocuments_PlacementId_Type",
                table: "OjtDocuments",
                columns: new[] { "PlacementId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_OjtPlacements_HostEstablishmentId",
                table: "OjtPlacements",
                column: "HostEstablishmentId");

            migrationBuilder.CreateIndex(
                name: "IX_OjtPlacements_MoaNo",
                table: "OjtPlacements",
                column: "MoaNo",
                unique: true,
                filter: "[MoaNo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OjtPlacements_OneLive",
                table: "OjtPlacements",
                column: "StudentOjtId",
                unique: true,
                filter: "[Status] IN ('Preparing','Ready')");

            migrationBuilder.CreateIndex(
                name: "IX_OjtPlacements_StudentOjtId_PlacementNo",
                table: "OjtPlacements",
                columns: new[] { "StudentOjtId", "PlacementNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OjtRequirements_Program_SemesterId",
                table: "OjtRequirements",
                columns: new[] { "Program", "SemesterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OjtRequirements_SemesterId",
                table: "OjtRequirements",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_PromissoryNotes_DeficiencyId",
                table: "PromissoryNotes",
                column: "DeficiencyId");

            migrationBuilder.CreateIndex(
                name: "IX_ResumeItems_ResumeProfileId",
                table: "ResumeItems",
                column: "ResumeProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_ResumeProfiles_StudentRegistrationId",
                table: "ResumeProfiles",
                column: "StudentRegistrationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SigningRequests_OfficeId_PeriodId_QueueNo",
                table: "SigningRequests",
                columns: new[] { "OfficeId", "PeriodId", "QueueNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SigningRequests_OneOpen",
                table: "SigningRequests",
                column: "ItemId",
                unique: true,
                filter: "[Status] IN ('Waiting','BeingChecked')");

            migrationBuilder.CreateIndex(
                name: "IX_StudentOjts_SemesterId",
                table: "StudentOjts",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentOjts_StudentRegistrationId_SemesterId",
                table: "StudentOjts",
                columns: new[] { "StudentRegistrationId", "SemesterId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClearanceCertificates");

            migrationBuilder.DropTable(
                name: "ClearanceNoteTemplates");

            migrationBuilder.DropTable(
                name: "ClearanceSignatories");

            migrationBuilder.DropTable(
                name: "DtrPunches");

            migrationBuilder.DropTable(
                name: "JournalImages");

            migrationBuilder.DropTable(
                name: "OjtDocuments");

            migrationBuilder.DropTable(
                name: "OjtRequirements");

            migrationBuilder.DropTable(
                name: "PromissoryNotes");

            migrationBuilder.DropTable(
                name: "ResumeItems");

            migrationBuilder.DropTable(
                name: "SigningRequests");

            migrationBuilder.DropTable(
                name: "StoredFiles");

            migrationBuilder.DropTable(
                name: "DutyDays");

            migrationBuilder.DropTable(
                name: "Deficiencies");

            migrationBuilder.DropTable(
                name: "ResumeProfiles");

            migrationBuilder.DropTable(
                name: "ClearanceItems");

            migrationBuilder.DropTable(
                name: "OjtPlacements");

            migrationBuilder.DropTable(
                name: "ClearanceOffices");

            migrationBuilder.DropTable(
                name: "Clearances");

            migrationBuilder.DropTable(
                name: "HostEstablishments");

            migrationBuilder.DropTable(
                name: "StudentOjts");

            migrationBuilder.DropTable(
                name: "ClearancePeriods");

            migrationBuilder.DropColumn(
                name: "IsInternship",
                table: "Subjects");
        }
    }
}
