using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Phase 7: reminders (when sent, and the reminder's own private link) and the "request not completed" notice on
/// appointments, with partial indexes for the background upkeep. Existing rows start with nothing sent, so
/// confirmed appointments in the next 24 hours get their reminder after the deploy.
/// </summary>
public partial class _20261208124336_AddAppointmentNotices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "expiry_notice_sent_utc",
            table: "appointments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "reminder_sent_utc",
            table: "appointments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "reminder_token_hash",
            table: "appointments",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_appointments_expiry_notice_due",
            table: "appointments",
            column: "hold_expires_utc",
            filter: "status IN ('Unverified', 'Expired') AND expiry_notice_sent_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_appointments_reminder_due",
            table: "appointments",
            column: "start_utc",
            filter: "status = 'Confirmed' AND reminder_sent_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_appointments_reminder_token_hash",
            table: "appointments",
            column: "reminder_token_hash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_appointments_expiry_notice_due",
            table: "appointments");

        migrationBuilder.DropIndex(
            name: "ix_appointments_reminder_due",
            table: "appointments");

        migrationBuilder.DropIndex(
            name: "ix_appointments_reminder_token_hash",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "expiry_notice_sent_utc",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "reminder_sent_utc",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "reminder_token_hash",
            table: "appointments");
    }
}
