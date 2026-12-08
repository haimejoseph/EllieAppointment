using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Phase 6: who cancelled an appointment, and the business's follow-up note (contacted, outcome, notes) on
/// appointments and inquiries. Existing rows start with no note (outcome <c>None</c>); no new tables.
/// </summary>
public partial class _20261208073334_AddAppointmentManagement : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "follow_up_contacted",
            table: "inquiries",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "follow_up_notes",
            table: "inquiries",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "follow_up_outcome",
            table: "inquiries",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "None");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "follow_up_updated_utc",
            table: "inquiries",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "cancelled_by",
            table: "appointments",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "follow_up_contacted",
            table: "appointments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "follow_up_notes",
            table: "appointments",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "follow_up_outcome",
            table: "appointments",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "None");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "follow_up_updated_utc",
            table: "appointments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_inquiries_follow_up_outcome",
            table: "inquiries",
            sql: "follow_up_outcome IN ('None', 'Booked', 'NotInterested', 'NoReply', 'Other')");

        // Before Phase 6 only the business could cancel (by hand), so earlier cancellations are the business's.
        migrationBuilder.Sql("UPDATE appointments SET cancelled_by = 'Business' WHERE status = 'Cancelled';");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appointments_cancelled_by",
            table: "appointments",
            sql: "(status = 'Cancelled') = (cancelled_by IS NOT NULL) AND (cancelled_by IS NULL OR cancelled_by IN ('Customer', 'Business'))");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appointments_follow_up_outcome",
            table: "appointments",
            sql: "follow_up_outcome IN ('None', 'Booked', 'NotInterested', 'NoReply', 'Other')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_inquiries_follow_up_outcome",
            table: "inquiries");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appointments_cancelled_by",
            table: "appointments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appointments_follow_up_outcome",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "follow_up_contacted",
            table: "inquiries");

        migrationBuilder.DropColumn(
            name: "follow_up_notes",
            table: "inquiries");

        migrationBuilder.DropColumn(
            name: "follow_up_outcome",
            table: "inquiries");

        migrationBuilder.DropColumn(
            name: "follow_up_updated_utc",
            table: "inquiries");

        migrationBuilder.DropColumn(
            name: "cancelled_by",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "follow_up_contacted",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "follow_up_notes",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "follow_up_outcome",
            table: "appointments");

        migrationBuilder.DropColumn(
            name: "follow_up_updated_utc",
            table: "appointments");
    }
}
