using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClearanceTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ClearancePeriods_SemesterId",
                table: "ClearancePeriods");

            migrationBuilder.AddColumn<Guid>(
                name: "ClearanceTypeId",
                table: "ClearancePeriods",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("c1ea0000-0000-4000-8000-000000000001")); // existing periods are the semester clearance's

            migrationBuilder.CreateTable(
                name: "ClearanceTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ClearanceTypeOffices",
                columns: table => new
                {
                    ClearanceTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfficeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceTypeOffices", x => new { x.ClearanceTypeId, x.OfficeId });
                    table.ForeignKey(
                        name: "FK_ClearanceTypeOffices_ClearanceOffices_OfficeId",
                        column: x => x.OfficeId,
                        principalTable: "ClearanceOffices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ClearanceTypeOffices_ClearanceTypes_ClearanceTypeId",
                        column: x => x.ClearanceTypeId,
                        principalTable: "ClearanceTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "ClearanceTypes",
                columns: new[] { "Id", "IsActive", "Name" },
                values: new object[] { new Guid("c1ea0000-0000-4000-8000-000000000001"), true, "Semester clearance" });

            // The semester clearance keeps every office the school already has.
            migrationBuilder.Sql("INSERT INTO ClearanceTypeOffices (ClearanceTypeId, OfficeId) SELECT 'c1ea0000-0000-4000-8000-000000000001', Id FROM ClearanceOffices;");

            migrationBuilder.CreateIndex(
                name: "IX_ClearancePeriods_ClearanceTypeId",
                table: "ClearancePeriods",
                column: "ClearanceTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ClearancePeriods_SemesterId_ClearanceTypeId",
                table: "ClearancePeriods",
                columns: new[] { "SemesterId", "ClearanceTypeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceTypeOffices_OfficeId",
                table: "ClearanceTypeOffices",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceTypes_Name",
                table: "ClearanceTypes",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ClearancePeriods_ClearanceTypes_ClearanceTypeId",
                table: "ClearancePeriods",
                column: "ClearanceTypeId",
                principalTable: "ClearanceTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClearancePeriods_ClearanceTypes_ClearanceTypeId",
                table: "ClearancePeriods");

            migrationBuilder.DropTable(
                name: "ClearanceTypeOffices");

            migrationBuilder.DropTable(
                name: "ClearanceTypes");

            migrationBuilder.DropIndex(
                name: "IX_ClearancePeriods_ClearanceTypeId",
                table: "ClearancePeriods");

            migrationBuilder.DropIndex(
                name: "IX_ClearancePeriods_SemesterId_ClearanceTypeId",
                table: "ClearancePeriods");

            migrationBuilder.DropColumn(
                name: "ClearanceTypeId",
                table: "ClearancePeriods");

            migrationBuilder.CreateIndex(
                name: "IX_ClearancePeriods_SemesterId",
                table: "ClearancePeriods",
                column: "SemesterId",
                unique: true);
        }
    }
}
