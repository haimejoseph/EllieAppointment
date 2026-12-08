using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Phase 8: each client's site design, colors, text, contact details, and picture keys. The app role may only read
/// themes (the public site); the super-admin saves them through system access. Existing clients have no row and show
/// the default theme until one is saved.
/// </summary>
public partial class _20261208140005_AddClientThemes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "client_themes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                design = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                primary_color = table.Column<string>(type: "character(7)", fixedLength: true, maxLength: 7, nullable: false),
                background_color = table.Column<string>(type: "character(7)", fixedLength: true, maxLength: 7, nullable: false),
                text_color = table.Column<string>(type: "character(7)", fixedLength: true, maxLength: 7, nullable: false),
                hero_heading = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                hero_text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                about_heading = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                about_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                contact_phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                contact_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                facebook_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                instagram_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                logo_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                hero_image_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                about_image_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_client_themes", x => x.id);
                table.CheckConstraint("ck_client_themes_colors", "primary_color ~ '^#[0-9a-f]{6}$' AND background_color ~ '^#[0-9a-f]{6}$' AND text_color ~ '^#[0-9a-f]{6}$'");
                table.CheckConstraint("ck_client_themes_design", "design IN ('Fresh', 'Bold', 'Elegant')");
                table.ForeignKey(
                    name: "fk_client_themes_clients_client_id",
                    column: x => x.client_id,
                    principalTable: "clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_client_themes_client_id",
            table: "client_themes",
            column: "client_id",
            unique: true);

        migrationBuilder.EnableClientIsolation("client_themes", appCanWrite: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableClientIsolation("client_themes");

        migrationBuilder.DropTable(
            name: "client_themes");
    }
}
