using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OjtPapers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Height",
                table: "ResumeProfiles",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "JuniorHighAddress",
                table: "ResumeProfiles",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "JuniorHighSchool",
                table: "ResumeProfiles",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "JuniorHighYears",
                table: "ResumeProfiles",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "PhotoFileId",
                table: "ResumeProfiles",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Religion",
                table: "ResumeProfiles",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SeniorHighAddress",
                table: "ResumeProfiles",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SeniorHighSchool",
                table: "ResumeProfiles",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SeniorHighStrand",
                table: "ResumeProfiles",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SeniorHighYears",
                table: "ResumeProfiles",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TertiaryYears",
                table: "ResumeProfiles",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Weight",
                table: "ResumeProfiles",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "MoaAcademicHead",
                table: "OjtPlacements",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MoaSchoolAddress",
                table: "OjtPlacements",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MoaSchoolAdministrator",
                table: "OjtPlacements",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MoaSigningPlace",
                table: "OjtPlacements",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OjtPaperDetails",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    SchoolAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SigningPlace = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    SchoolAdministrator = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AcademicHead = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ProgramHeadItp = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ProgramHeadHrs = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ProgramHeadHra = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ContactNumber = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    UsesLetterheadPaper = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OjtPaperDetails", x => x.Id);
                    table.CheckConstraint("CK_OjtPaperDetails_Singleton", "[Id] = 1");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OjtPaperDetails");

            migrationBuilder.DropColumn(
                name: "Height",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "JuniorHighAddress",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "JuniorHighSchool",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "JuniorHighYears",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "PhotoFileId",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "Religion",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "SeniorHighAddress",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "SeniorHighSchool",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "SeniorHighStrand",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "SeniorHighYears",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "TertiaryYears",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "Weight",
                table: "ResumeProfiles");

            migrationBuilder.DropColumn(
                name: "MoaAcademicHead",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "MoaSchoolAddress",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "MoaSchoolAdministrator",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "MoaSigningPlace",
                table: "OjtPlacements");
        }
    }
}
