using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Client billing state: the trial and paid-until date, the billing day, grace days, and the overdue flag.
/// </summary>
public partial class _20261202015219_AddClientSubscription : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "billing_anchor",
            table: "clients",
            type: "date",
            nullable: false,
            defaultValue: new DateOnly(1, 1, 1));

        migrationBuilder.AddColumn<int>(
            name: "grace_days",
            table: "clients",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateOnly>(
            name: "overdue_flagged_on",
            table: "clients",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "paid_until",
            table: "clients",
            type: "date",
            nullable: false,
            defaultValue: new DateOnly(1, 1, 1));

        // Clients created before billing existed get the trial they would have had: 14 days from their start,
        // counted in their own time zone, and the default grace days.
        migrationBuilder.Sql("""
            UPDATE clients
            SET billing_anchor = (created_utc AT TIME ZONE time_zone)::date + 14,
                paid_until = (created_utc AT TIME ZONE time_zone)::date + 14,
                grace_days = 7;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "billing_anchor",
            table: "clients");

        migrationBuilder.DropColumn(
            name: "grace_days",
            table: "clients");

        migrationBuilder.DropColumn(
            name: "overdue_flagged_on",
            table: "clients");

        migrationBuilder.DropColumn(
            name: "paid_until",
            table: "clients");
    }
}
