using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// The audit log of admin and super-admin actions.
/// </summary>
public partial class _20261202020848_AddAuditLog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "audit_log",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: true),
                action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                summary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                target_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_log", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_log_client_id_occurred_utc",
            table: "audit_log",
            columns: new[] { "client_id", "occurred_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_log_occurred_utc",
            table: "audit_log",
            column: "occurred_utc");

        // Super-admin only, and append-only: no role may change or delete an entry.
        migrationBuilder.EnableSystemOnlyAccess("audit_log");
        migrationBuilder.MakeAppendOnly("audit_log");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableSystemOnlyAccess("audit_log");

        migrationBuilder.DropTable(
            name: "audit_log");
    }
}
