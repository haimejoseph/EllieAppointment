using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261210022254_AddClientDataErasure : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "cancelled_utc",
            table: "clients",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "data_erased_utc",
            table: "clients",
            type: "timestamp with time zone",
            nullable: true);

        // Clients cancelled before this column existed start their kept period now: their real date is unknown.
        migrationBuilder.Sql("UPDATE clients SET cancelled_utc = now() WHERE status = 'Cancelled';");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "cancelled_utc",
            table: "clients");

        migrationBuilder.DropColumn(
            name: "data_erased_utc",
            table: "clients");
    }
}
