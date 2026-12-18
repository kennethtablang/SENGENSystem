using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClearanceHoldsAndFileBackups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BackupClearanceProofs",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "BackupFrequency",
                table: "SystemSettings",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Weekly");

            migrationBuilder.AddColumn<DateOnly>(
                name: "BackupLastRunOn",
                table: "SystemSettings",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BackupMedicalCertificates",
                table: "SystemSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "BackupRemoveAfterDays",
                table: "SystemSettings",
                type: "int",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAtUtc",
                table: "StoredFiles",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MoaTermsAcceptedAtUtc",
                table: "OjtPlacements",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MoaTermsAcceptedByName",
                table: "OjtPlacements",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MoaTermsAcceptedByUserId",
                table: "OjtPlacements",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MoaTermsFileId",
                table: "OjtPlacements",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ClearanceOverrides",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SemesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    GrantedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    GrantedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceOverrides", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClearanceOverrides_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClearanceOverrides_StudentRegistrations_StudentRegistrationId",
                        column: x => x.StudentRegistrationId,
                        principalTable: "StudentRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FileBackups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    IsAutomatic = table.Column<bool>(type: "bit", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FileCount = table.Column<int>(type: "int", nullable: false),
                    StudentCount = table.Column<int>(type: "int", nullable: false),
                    TotalBytes = table.Column<long>(type: "bigint", nullable: false),
                    HasMedical = table.Column<bool>(type: "bit", nullable: false),
                    DownloadStartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ZipBytes = table.Column<long>(type: "bigint", nullable: true),
                    DownloadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DownloadedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RemoveAfterUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClearedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileBackups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FileBackupItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BackupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Path = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    StudentNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    StudentName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Program = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Section = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Term = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileBackupItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FileBackupItems_FileBackups_BackupId",
                        column: x => x.BackupId,
                        principalTable: "FileBackups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceOverrides_SemesterId_StudentRegistrationId",
                table: "ClearanceOverrides",
                columns: new[] { "SemesterId", "StudentRegistrationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceOverrides_StudentRegistrationId",
                table: "ClearanceOverrides",
                column: "StudentRegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_FileBackupItems_BackupId",
                table: "FileBackupItems",
                column: "BackupId");

            migrationBuilder.CreateIndex(
                name: "IX_FileBackupItems_FileId",
                table: "FileBackupItems",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FileBackups_Name",
                table: "FileBackups",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClearanceOverrides");

            migrationBuilder.DropTable(
                name: "FileBackupItems");

            migrationBuilder.DropTable(
                name: "FileBackups");

            migrationBuilder.DropColumn(
                name: "BackupClearanceProofs",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "BackupFrequency",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "BackupLastRunOn",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "BackupMedicalCertificates",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "BackupRemoveAfterDays",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "ArchivedAtUtc",
                table: "StoredFiles");

            migrationBuilder.DropColumn(
                name: "MoaTermsAcceptedAtUtc",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "MoaTermsAcceptedByName",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "MoaTermsAcceptedByUserId",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "MoaTermsFileId",
                table: "OjtPlacements");
        }
    }
}
