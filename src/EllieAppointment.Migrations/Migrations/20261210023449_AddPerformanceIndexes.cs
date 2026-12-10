using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261210023449_AddPerformanceIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_inquiries_created_utc",
            table: "inquiries",
            column: "created_utc");

        migrationBuilder.CreateIndex(
            name: "ix_appointments_branch_id_created_utc",
            table: "appointments",
            columns: new[] { "branch_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_appointments_hold_running",
            table: "appointments",
            column: "hold_expires_utc",
            filter: "status = 'Unverified'");

        migrationBuilder.CreateIndex(
            name: "ix_appointments_to_complete",
            table: "appointments",
            column: "end_utc",
            filter: "status = 'Confirmed'");

        migrationBuilder.CreateIndex(
            name: "ix_appointments_unfinished_created",
            table: "appointments",
            column: "created_utc",
            filter: "status IN ('Unverified', 'Expired')");

        // EF Core cannot describe an index on an expression; the queries compare lower(customer_email).
        migrationBuilder.Sql("CREATE INDEX ix_appointments_client_id_email_created ON appointments (client_id, lower(customer_email), created_utc);");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX ix_appointments_client_id_email_created;");

        migrationBuilder.DropIndex(
            name: "ix_inquiries_created_utc",
            table: "inquiries");

        migrationBuilder.DropIndex(
            name: "ix_appointments_branch_id_created_utc",
            table: "appointments");

        migrationBuilder.DropIndex(
            name: "ix_appointments_hold_running",
            table: "appointments");

        migrationBuilder.DropIndex(
            name: "ix_appointments_to_complete",
            table: "appointments");

        migrationBuilder.DropIndex(
            name: "ix_appointments_unfinished_created",
            table: "appointments");
    }
}
