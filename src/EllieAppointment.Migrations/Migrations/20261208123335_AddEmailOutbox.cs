using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Phase 7: the email outbox. Only the system role may use it: it spans every client and holds working codes and
/// links until each email is sent (then a check constraint makes sure the content is gone).
/// </summary>
public partial class _20261208123335_AddEmailOutbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "email_outbox",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: true),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                priority = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                to_address = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                sender_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                reply_to = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                text_body = table.Column<string>(type: "text", nullable: true),
                html_body = table.Column<string>(type: "text", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                next_attempt_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                send_before_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                last_error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                sent_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                provider_message_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_email_outbox", x => x.id);
                table.CheckConstraint("ck_email_outbox_content", "(status = 'Pending' AND to_address IS NOT NULL AND subject IS NOT NULL AND text_body IS NOT NULL AND html_body IS NOT NULL) OR (status <> 'Pending' AND to_address IS NULL AND subject IS NULL AND text_body IS NULL AND html_body IS NULL AND sender_name IS NULL AND reply_to IS NULL)");
                table.CheckConstraint("ck_email_outbox_kind", "kind IN ('AppointmentCode', 'AccountLink', 'DailyLimitWarning', 'Confirmation', 'NewAppointmentAlert', 'Changed', 'ChangeAlert', 'Cancelled', 'CancellationAlert', 'Reminder', 'RequestExpired', 'ContactMessage', 'AccountNotice', 'OverdueClients')");
                table.CheckConstraint("ck_email_outbox_status", "status IN ('Pending', 'Sent', 'Failed', 'Expired')");
            });

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_due",
            table: "email_outbox",
            columns: new[] { "priority", "next_attempt_utc" },
            filter: "status = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_finished_utc",
            table: "email_outbox",
            column: "finished_utc");

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_kind_created_utc",
            table: "email_outbox",
            columns: new[] { "kind", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_sent_utc",
            table: "email_outbox",
            column: "sent_utc");

        migrationBuilder.EnableSystemOnlyAccess("email_outbox");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableSystemOnlyAccess("email_outbox");

        migrationBuilder.DropTable(
            name: "email_outbox");
    }
}
