using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Which branches each branch manager may work with, isolated per client like every client-owned table.
/// </summary>
public partial class _20261202021625_AddBranchManagers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "branch_managers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_branch_managers", x => x.id);
                table.ForeignKey(
                    name: "fk_branch_managers_branches_branch_id",
                    column: x => x.branch_id,
                    principalTable: "branches",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_branch_managers_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_branch_managers_branch_id",
            table: "branch_managers",
            column: "branch_id");

        migrationBuilder.CreateIndex(
            name: "ix_branch_managers_client_id",
            table: "branch_managers",
            column: "client_id");

        migrationBuilder.CreateIndex(
            name: "ix_branch_managers_user_id_branch_id",
            table: "branch_managers",
            columns: new[] { "user_id", "branch_id" },
            unique: true);

        migrationBuilder.EnableClientIsolation("branch_managers");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableClientIsolation("branch_managers");

        migrationBuilder.DropTable(
            name: "branch_managers");
    }
}
