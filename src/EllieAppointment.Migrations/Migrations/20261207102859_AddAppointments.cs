using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Appointments, their service lines, customers, and inquiries, isolated per client like every client-owned table,
/// with foreign keys that include <c>client_id</c>. The double-booking guard is an exclusion constraint: no two
/// appointments of one staff member whose taken times (buffers included) overlap, among the statuses that keep their
/// time. <c>btree_gist</c> lets the constraint compare staff IDs with <c>=</c> in its GiST index.
/// </summary>
public partial class _20261207102859_AddAppointments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

        migrationBuilder.CreateTable(
            name: "customers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                normalized_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                mobile = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_customers", x => x.id);
                table.UniqueConstraint("ak_customers_client_id_id", x => new { x.client_id, x.id });
            });

        migrationBuilder.CreateTable(
            name: "inquiries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                mobile = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                service_id = table.Column<Guid>(type: "uuid", nullable: true),
                staff_id = table.Column<Guid>(type: "uuid", nullable: true),
                requested_start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inquiries", x => x.id);
                table.CheckConstraint("ck_inquiries_kind", "kind IN ('AppointmentRequest', 'ContactMessage')");
                table.ForeignKey(
                    name: "fk_inquiries_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_inquiries_services_client_id_service_id",
                    columns: x => new { x.client_id, x.service_id },
                    principalTable: "services",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_inquiries_staff_client_id_staff_id",
                    columns: x => new { x.client_id, x.staff_id },
                    principalTable: "staff",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appointments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                blocked_start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                blocked_end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                customer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                customer_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                customer_mobile = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                hold_expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                code_attempts = table.Column<int>(type: "integer", nullable: false),
                codes_sent = table.Column<int>(type: "integer", nullable: false),
                code_sent_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                manage_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                manage_token_expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                confirmed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                status_changed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appointments", x => x.id);
                table.UniqueConstraint("ak_appointments_client_id_id", x => new { x.client_id, x.id });
                table.CheckConstraint("ck_appointments_status", "status IN ('Unverified', 'Confirmed', 'Cancelled', 'Expired', 'Completed', 'NoShow')");
                table.CheckConstraint("ck_appointments_times", "start_utc < end_utc AND blocked_start_utc <= start_utc AND end_utc <= blocked_end_utc");
                table.ForeignKey(
                    name: "fk_appointments_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appointments_customers_client_id_customer_id",
                    columns: x => new { x.client_id, x.customer_id },
                    principalTable: "customers",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appointments_staff_client_id_staff_id",
                    columns: x => new { x.client_id, x.staff_id },
                    principalTable: "staff",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appointment_services",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                service_id = table.Column<Guid>(type: "uuid", nullable: false),
                service_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                duration_minutes = table.Column<int>(type: "integer", nullable: false),
                buffer_before_minutes = table.Column<int>(type: "integer", nullable: false),
                buffer_after_minutes = table.Column<int>(type: "integer", nullable: false),
                price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appointment_services", x => x.id);
                table.CheckConstraint("ck_appointment_services_minutes", "duration_minutes > 0 AND buffer_before_minutes >= 0 AND buffer_after_minutes >= 0");
                table.ForeignKey(
                    name: "fk_appointment_services_appointments_client_id_appointment_id",
                    columns: x => new { x.client_id, x.appointment_id },
                    principalTable: "appointments",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appointment_services_services_client_id_service_id",
                    columns: x => new { x.client_id, x.service_id },
                    principalTable: "services",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_appointment_services_client_id_appointment_id",
            table: "appointment_services",
            columns: new[] { "client_id", "appointment_id" });

        migrationBuilder.CreateIndex(
            name: "ix_appointment_services_client_id_service_id",
            table: "appointment_services",
            columns: new[] { "client_id", "service_id" });

        migrationBuilder.CreateIndex(
            name: "ix_appointments_branch_id_start_utc",
            table: "appointments",
            columns: new[] { "branch_id", "start_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_appointments_client_id_branch_id",
            table: "appointments",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_appointments_client_id_customer_id",
            table: "appointments",
            columns: new[] { "client_id", "customer_id" });

        migrationBuilder.CreateIndex(
            name: "ix_appointments_client_id_staff_id",
            table: "appointments",
            columns: new[] { "client_id", "staff_id" });

        migrationBuilder.CreateIndex(
            name: "ix_appointments_manage_token_hash",
            table: "appointments",
            column: "manage_token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appointments_staff_id_start_utc",
            table: "appointments",
            columns: new[] { "staff_id", "start_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_customers_client_id_normalized_email",
            table: "customers",
            columns: new[] { "client_id", "normalized_email" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_inquiries_branch_id_created_utc",
            table: "inquiries",
            columns: new[] { "branch_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_inquiries_client_id_branch_id",
            table: "inquiries",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_inquiries_client_id_service_id",
            table: "inquiries",
            columns: new[] { "client_id", "service_id" });

        migrationBuilder.CreateIndex(
            name: "ix_inquiries_client_id_staff_id",
            table: "inquiries",
            columns: new[] { "client_id", "staff_id" });

        // Keep the status list in step with Appointment.TimeHoldingStatuses. Ranges include the start and exclude
        // the end, so an appointment may start exactly when the previous one (with its buffer) ends.
        migrationBuilder.Sql("""
            ALTER TABLE appointments ADD CONSTRAINT ex_appointments_staff_time
                EXCLUDE USING gist (staff_id WITH =, tstzrange(blocked_start_utc, blocked_end_utc, '[)') WITH &&)
                WHERE (status IN ('Unverified', 'Confirmed', 'Completed', 'NoShow'));
            """);

        migrationBuilder.EnableClientIsolation("customers");
        migrationBuilder.EnableClientIsolation("appointments");
        migrationBuilder.EnableClientIsolation("appointment_services");
        migrationBuilder.EnableClientIsolation("inquiries");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableClientIsolation("inquiries");
        migrationBuilder.DisableClientIsolation("appointment_services");
        migrationBuilder.DisableClientIsolation("appointments");
        migrationBuilder.DisableClientIsolation("customers");

        migrationBuilder.DropTable(
            name: "appointment_services");

        migrationBuilder.DropTable(
            name: "inquiries");

        migrationBuilder.DropTable(
            name: "appointments");

        migrationBuilder.DropTable(
            name: "customers");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:btree_gist", ",,");
    }
}
