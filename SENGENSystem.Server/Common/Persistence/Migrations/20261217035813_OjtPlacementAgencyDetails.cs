using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OjtPlacementAgencyDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HteContactNo",
                table: "OjtPlacements",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "HteHeadName",
                table: "OjtPlacements",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "HteHeadTitle",
                table: "OjtPlacements",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            // Existing placements start from their agency's current details.
            migrationBuilder.Sql(
                "UPDATE p SET p.[HteHeadName] = h.[HeadName], p.[HteHeadTitle] = h.[HeadTitle], p.[HteContactNo] = h.[ContactNo] " +
                "FROM [OjtPlacements] p JOIN [HostEstablishments] h ON h.[Id] = p.[HostEstablishmentId];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HteContactNo",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "HteHeadName",
                table: "OjtPlacements");

            migrationBuilder.DropColumn(
                name: "HteHeadTitle",
                table: "OjtPlacements");
        }
    }
}
