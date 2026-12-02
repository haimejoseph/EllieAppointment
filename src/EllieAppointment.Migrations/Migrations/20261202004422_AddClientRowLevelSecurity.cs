using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Row-level security for the tables of Phase 1. Clients and their hostnames are read-only for the app role:
/// only the super-admin (system access) changes them.
/// </summary>
public partial class _20261202004422_AddClientRowLevelSecurity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateClientIsolationRoles();
        migrationBuilder.EnableClientIsolation("clients", clientColumn: "id", appCanWrite: false);
        migrationBuilder.EnableClientIsolation("client_domains", appCanWrite: false);
        migrationBuilder.EnableClientIsolation("branches");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableClientIsolation("branches");
        migrationBuilder.DisableClientIsolation("client_domains");
        migrationBuilder.DisableClientIsolation("clients");
        migrationBuilder.DropClientIsolationRoles();
    }
}
