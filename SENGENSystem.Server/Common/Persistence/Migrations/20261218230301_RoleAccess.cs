using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SENGENSystem.Server.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RoleAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RoleFunctionRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Function = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Allowed = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleFunctionRules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoleFunctionRules_Function_Role",
                table: "RoleFunctionRules",
                columns: new[] { "Function", "Role" },
                unique: true);

            // An unfinished OJT is a note now and holds no clearance (INT-05), so the holds it had posted are lifted.
            migrationBuilder.Sql(
                """
                UPDATE Deficiencies
                   SET Status = 'Settled', ResolvedAtUtc = SYSUTCDATETIME(),
                       ReviewRemarks = 'An unfinished OJT no longer holds the clearance.'
                 WHERE Source = 'Ojt' AND Status IN ('Open', 'ProofSubmitted');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RoleFunctionRules");
        }
    }
}
