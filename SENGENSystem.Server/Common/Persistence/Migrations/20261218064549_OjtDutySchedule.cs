using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OjtDutySchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OjtDutyHours",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Day = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    StartMinutes = table.Column<int>(type: "int", nullable: false),
                    EndMinutes = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OjtDutyHours", x => x.Id);
                    table.CheckConstraint("CK_OjtDutyHours_Minutes", "[StartMinutes] BETWEEN 0 AND 1439 AND [EndMinutes] BETWEEN 0 AND 1439");
                    table.ForeignKey(
                        name: "FK_OjtDutyHours_OjtPlacements_PlacementId",
                        column: x => x.PlacementId,
                        principalTable: "OjtPlacements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OjtDutyHours_PlacementId_Day",
                table: "OjtDutyHours",
                columns: new[] { "PlacementId", "Day" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OjtDutyHours");
        }
    }
}
