using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Client subscription payments, with their receipt references.
/// </summary>
public partial class _20261202015818_AddPayments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "payments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                months_covered = table.Column<int>(type: "integer", nullable: false),
                method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                reference_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                paid_on = table.Column<DateOnly>(type: "date", nullable: false),
                notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                period_start = table.Column<DateOnly>(type: "date", nullable: false),
                period_end = table.Column<DateOnly>(type: "date", nullable: false),
                recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                recorded_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                corrected_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                corrected_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                voided_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                voided_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                void_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                receipt_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                receipt_content_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                receipt_file_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                receipt_size = table.Column<long>(type: "bigint", nullable: true),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payments", x => x.id);
                table.ForeignKey(
                    name: "fk_payments_clients_client_id",
                    column: x => x.client_id,
                    principalTable: "clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_payments_client_id_paid_on",
            table: "payments",
            columns: new[] { "client_id", "paid_on" });

        // Payments are for the super-admin only: a client's own admin users never see them.
        migrationBuilder.EnableSystemOnlyAccess("payments");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableSystemOnlyAccess("payments");

        migrationBuilder.DropTable(
            name: "payments");
    }
}
