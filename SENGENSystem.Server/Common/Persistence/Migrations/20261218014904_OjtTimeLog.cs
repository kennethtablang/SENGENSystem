using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OjtTimeLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DtrLogEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PunchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BeforeInUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BeforeOutUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AfterInUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AfterOutUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DtrLogEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DtrLogEntries_OjtPlacements_PlacementId",
                        column: x => x.PlacementId,
                        principalTable: "OjtPlacements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DtrPunches_OneOpen",
                table: "DtrPunches",
                column: "DutyDayId",
                unique: true,
                filter: "[TimeOutUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DtrLogEntries_PlacementId_WorkDate",
                table: "DtrLogEntries",
                columns: new[] { "PlacementId", "WorkDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DtrLogEntries");

            migrationBuilder.DropIndex(
                name: "IX_DtrPunches_OneOpen",
                table: "DtrPunches");
        }
    }
}
