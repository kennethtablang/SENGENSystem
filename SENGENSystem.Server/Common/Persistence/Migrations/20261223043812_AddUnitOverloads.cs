using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUnitOverloads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "MaxEnlistmentUnitsPerStudent",
                table: "SystemSettings",
                type: "int",
                nullable: false,
                defaultValue: 25,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0);

            // FR-ENL-09: the unit limit is 25 by default. An installation still on 0 (no limit)
            // never had it set, since 0 was the old default, so it gets 25 as well. The Parameters
            // page can set any other value, 0 included, afterwards.
            migrationBuilder.Sql("UPDATE [SystemSettings] SET [MaxEnlistmentUnitsPerStudent] = 25 WHERE [MaxEnlistmentUnitsPerStudent] = 0;");

            migrationBuilder.CreateTable(
                name: "UnitOverloads",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SemesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MaxUnits = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    GrantedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    GrantedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnitOverloads", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UnitOverloads_Semesters_SemesterId",
                        column: x => x.SemesterId,
                        principalTable: "Semesters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UnitOverloads_StudentRegistrations_StudentRegistrationId",
                        column: x => x.StudentRegistrationId,
                        principalTable: "StudentRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UnitOverloads_SemesterId",
                table: "UnitOverloads",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_UnitOverloads_StudentRegistrationId_SemesterId",
                table: "UnitOverloads",
                columns: new[] { "StudentRegistrationId", "SemesterId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UnitOverloads");

            migrationBuilder.AlterColumn<int>(
                name: "MaxEnlistmentUnitsPerStudent",
                table: "SystemSettings",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 25);
        }
    }
}
