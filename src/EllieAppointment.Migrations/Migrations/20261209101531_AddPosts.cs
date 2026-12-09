using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Phase 8b: the optional Posts module per client (with an optional limit on the space its pictures use), and the
/// posts and post pictures tables, isolated per client. A picture's foreign key includes <c>client_id</c>, so it can
/// never belong to another client's post.
/// </summary>
public partial class _20261209101531_AddPosts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "post_storage_megabytes",
            table: "clients",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "posts_enabled",
            table: "clients",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "posts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                slug = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                published_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cover_image_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_posts", x => x.id);
                table.UniqueConstraint("ak_posts_client_id_id", x => new { x.client_id, x.id });
                table.CheckConstraint("ck_posts_status", "status IN ('Draft', 'Published')");
                table.ForeignKey(
                    name: "fk_posts_clients_client_id",
                    column: x => x.client_id,
                    principalTable: "clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "post_images",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                post_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                thumbnail_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                alt_text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_post_images", x => x.id);
                table.CheckConstraint("ck_post_images_size_bytes", "size_bytes > 0");
                table.ForeignKey(
                    name: "fk_post_images_posts_client_id_post_id",
                    columns: x => new { x.client_id, x.post_id },
                    principalTable: "posts",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_post_images_client_id_post_id",
            table: "post_images",
            columns: new[] { "client_id", "post_id" });

        migrationBuilder.CreateIndex(
            name: "ix_posts_client_id_slug",
            table: "posts",
            columns: new[] { "client_id", "slug" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_posts_client_id_status_published_utc",
            table: "posts",
            columns: new[] { "client_id", "status", "published_utc" });

        migrationBuilder.EnableClientIsolation("posts");
        migrationBuilder.EnableClientIsolation("post_images");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableClientIsolation("post_images");
        migrationBuilder.DisableClientIsolation("posts");

        migrationBuilder.DropTable(
            name: "post_images");

        migrationBuilder.DropTable(
            name: "posts");

        migrationBuilder.DropColumn(
            name: "post_storage_megabytes",
            table: "clients");

        migrationBuilder.DropColumn(
            name: "posts_enabled",
            table: "clients");
    }
}
