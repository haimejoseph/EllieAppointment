using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Services, the branches that offer them, staff, and the services each staff member performs, isolated per client
/// like every client-owned table, plus an optional staff limit per client. The links' foreign keys include
/// <c>client_id</c>, so a link between two clients' rows is refused by the database itself.
/// </summary>
public partial class _20261207085329_AddServicesAndStaff : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "staff_limit",
            table: "clients",
            type: "integer",
            nullable: true);

        migrationBuilder.AddUniqueConstraint(
            name: "ak_branches_client_id_id",
            table: "branches",
            columns: new[] { "client_id", "id" });

        migrationBuilder.CreateTable(
            name: "services",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                duration_minutes = table.Column<int>(type: "integer", nullable: false),
                price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                buffer_before_minutes = table.Column<int>(type: "integer", nullable: false),
                buffer_after_minutes = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_services", x => x.id);
                table.UniqueConstraint("ak_services_client_id_id", x => new { x.client_id, x.id });
                table.ForeignKey(
                    name: "fk_services_clients_client_id",
                    column: x => x.client_id,
                    principalTable: "clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "staff",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                bio = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                photo_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                photo_updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff", x => x.id);
                table.UniqueConstraint("ak_staff_client_id_id", x => new { x.client_id, x.id });
                table.ForeignKey(
                    name: "fk_staff_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "branch_services",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                service_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_branch_services", x => x.id);
                table.ForeignKey(
                    name: "fk_branch_services_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_branch_services_services_client_id_service_id",
                    columns: x => new { x.client_id, x.service_id },
                    principalTable: "services",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "staff_services",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                service_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff_services", x => x.id);
                table.ForeignKey(
                    name: "fk_staff_services_services_client_id_service_id",
                    columns: x => new { x.client_id, x.service_id },
                    principalTable: "services",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_staff_services_staff_client_id_staff_id",
                    columns: x => new { x.client_id, x.staff_id },
                    principalTable: "staff",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_branch_services_branch_id_service_id",
            table: "branch_services",
            columns: new[] { "branch_id", "service_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_branch_services_client_id_branch_id",
            table: "branch_services",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_branch_services_client_id_service_id",
            table: "branch_services",
            columns: new[] { "client_id", "service_id" });

        migrationBuilder.CreateIndex(
            name: "ix_staff_client_id_branch_id",
            table: "staff",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_staff_services_client_id_service_id",
            table: "staff_services",
            columns: new[] { "client_id", "service_id" });

        migrationBuilder.CreateIndex(
            name: "ix_staff_services_client_id_staff_id",
            table: "staff_services",
            columns: new[] { "client_id", "staff_id" });

        migrationBuilder.CreateIndex(
            name: "ix_staff_services_staff_id_service_id",
            table: "staff_services",
            columns: new[] { "staff_id", "service_id" },
            unique: true);

        migrationBuilder.EnableClientIsolation("services");
        migrationBuilder.EnableClientIsolation("branch_services");
        migrationBuilder.EnableClientIsolation("staff");
        migrationBuilder.EnableClientIsolation("staff_services");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableClientIsolation("staff_services");
        migrationBuilder.DisableClientIsolation("staff");
        migrationBuilder.DisableClientIsolation("branch_services");
        migrationBuilder.DisableClientIsolation("services");

        migrationBuilder.DropTable(
            name: "branch_services");

        migrationBuilder.DropTable(
            name: "staff_services");

        migrationBuilder.DropTable(
            name: "services");

        migrationBuilder.DropTable(
            name: "staff");

        migrationBuilder.DropUniqueConstraint(
            name: "ak_branches_client_id_id",
            table: "branches");

        migrationBuilder.DropColumn(
            name: "staff_limit",
            table: "clients");
    }
}
