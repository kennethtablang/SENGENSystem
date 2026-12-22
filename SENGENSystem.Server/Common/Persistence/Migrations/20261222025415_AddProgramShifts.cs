using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProgramShifts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ProgramEntrySemesterId",
                table: "StudentRegistrations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShiftedFromProgram",
                table: "StudentRegistrations",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProgramShifts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromProgram = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ToProgram = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    SemesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CarriedOver = table.Column<int>(type: "int", nullable: false),
                    PreviousCredits = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ShiftedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ShiftedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProgramShifts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProgramShifts_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProgramShifts_StudentRegistrations_StudentRegistrationId",
                        column: x => x.StudentRegistrationId,
                        principalTable: "StudentRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudentRegistrations_ProgramEntrySemesterId",
                table: "StudentRegistrations",
                column: "ProgramEntrySemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_ProgramShifts_SemesterId",
                table: "ProgramShifts",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_ProgramShifts_StudentRegistrationId",
                table: "ProgramShifts",
                column: "StudentRegistrationId");

            migrationBuilder.AddForeignKey(
                name: "FK_StudentRegistrations_Semesters_ProgramEntrySemesterId",
                table: "StudentRegistrations",
                column: "ProgramEntrySemesterId",
                principalTable: "Semesters",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentRegistrations_Semesters_ProgramEntrySemesterId",
                table: "StudentRegistrations");

            migrationBuilder.DropTable(
                name: "ProgramShifts");

            migrationBuilder.DropIndex(
                name: "IX_StudentRegistrations_ProgramEntrySemesterId",
                table: "StudentRegistrations");

            migrationBuilder.DropColumn(
                name: "ProgramEntrySemesterId",
                table: "StudentRegistrations");

            migrationBuilder.DropColumn(
                name: "ShiftedFromProgram",
                table: "StudentRegistrations");
        }
    }
}
