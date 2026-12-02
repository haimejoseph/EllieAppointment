using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261202004048_AddClientsAndBranches : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "clients",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                slug = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_clients", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "branches",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                slug = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                address_line = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                province = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_branches", x => x.id);
                table.ForeignKey(
                    name: "fk_branches_clients_client_id",
                    column: x => x.client_id,
                    principalTable: "clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "client_domains",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                hostname = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                is_primary = table.Column<bool>(type: "boolean", nullable: false),
                is_verified = table.Column<bool>(type: "boolean", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_client_domains", x => x.id);
                table.ForeignKey(
                    name: "fk_client_domains_clients_client_id",
                    column: x => x.client_id,
                    principalTable: "clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_branches_client_id_slug",
            table: "branches",
            columns: new[] { "client_id", "slug" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_client_domains_hostname",
            table: "client_domains",
            column: "hostname",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_client_domains_one_primary_per_client",
            table: "client_domains",
            column: "client_id",
            unique: true,
            filter: "is_primary");

        migrationBuilder.CreateIndex(
            name: "ix_clients_slug",
            table: "clients",
            column: "slug",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "branches");

        migrationBuilder.DropTable(
            name: "client_domains");

        migrationBuilder.DropTable(
            name: "clients");
    }
}
