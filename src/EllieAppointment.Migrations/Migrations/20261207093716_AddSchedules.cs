using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EllieAppointment.Migrations.Migrations;

/// <summary>
/// Working times: branch and staff weekly hours, special hours, closed days, blocked time, staff time off, and each
/// branch's appointment rules (existing branches get the defaults), isolated per client like every client-owned table.
/// The foreign keys include <c>client_id</c>, so a row that points at another client's branch or staff is refused.
/// </summary>
public partial class _20261207093716_AddSchedules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "has_own_hours",
            table: "staff",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "rules_cancellation_cutoff_hours",
            table: "branches",
            type: "integer",
            nullable: false,
            defaultValue: 24);

        migrationBuilder.AddColumn<int>(
            name: "rules_max_days_ahead",
            table: "branches",
            type: "integer",
            nullable: false,
            defaultValue: 60);

        migrationBuilder.AddColumn<int>(
            name: "rules_minimum_notice_minutes",
            table: "branches",
            type: "integer",
            nullable: false,
            defaultValue: 120);

        migrationBuilder.AddColumn<int>(
            name: "rules_slot_interval_minutes",
            table: "branches",
            type: "integer",
            nullable: false,
            defaultValue: 30);

        migrationBuilder.CreateTable(
            name: "branch_blocked_times",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_branch_blocked_times", x => x.id);
                table.CheckConstraint("ck_branch_blocked_times_range", "start_utc < end_utc");
                table.ForeignKey(
                    name: "fk_branch_blocked_times_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "branch_closures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                first_date = table.Column<DateOnly>(type: "date", nullable: false),
                last_date = table.Column<DateOnly>(type: "date", nullable: false),
                reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_branch_closures", x => x.id);
                table.CheckConstraint("ck_branch_closures_dates", "first_date <= last_date");
                table.ForeignKey(
                    name: "fk_branch_closures_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "branch_hours",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                day = table.Column<int>(type: "integer", nullable: false),
                start_minute = table.Column<int>(type: "integer", nullable: false),
                end_minute = table.Column<int>(type: "integer", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_branch_hours", x => x.id);
                table.CheckConstraint("ck_branch_hours_clock_range", "start_minute >= 0 AND start_minute < end_minute AND end_minute <= 1440");
                table.ForeignKey(
                    name: "fk_branch_hours_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "special_hours",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                start_minute = table.Column<int>(type: "integer", nullable: false),
                end_minute = table.Column<int>(type: "integer", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_special_hours", x => x.id);
                table.CheckConstraint("ck_special_hours_clock_range", "start_minute >= 0 AND start_minute < end_minute AND end_minute <= 1440");
                table.ForeignKey(
                    name: "fk_special_hours_branches_client_id_branch_id",
                    columns: x => new { x.client_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "staff_hours",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                day = table.Column<int>(type: "integer", nullable: false),
                start_minute = table.Column<int>(type: "integer", nullable: false),
                end_minute = table.Column<int>(type: "integer", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff_hours", x => x.id);
                table.CheckConstraint("ck_staff_hours_clock_range", "start_minute >= 0 AND start_minute < end_minute AND end_minute <= 1440");
                table.ForeignKey(
                    name: "fk_staff_hours_staff_client_id_staff_id",
                    columns: x => new { x.client_id, x.staff_id },
                    principalTable: "staff",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "staff_time_off",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff_time_off", x => x.id);
                table.CheckConstraint("ck_staff_time_off_range", "start_utc < end_utc");
                table.ForeignKey(
                    name: "fk_staff_time_off_staff_client_id_staff_id",
                    columns: x => new { x.client_id, x.staff_id },
                    principalTable: "staff",
                    principalColumns: new[] { "client_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_branches_rules",
            table: "branches",
            sql: "rules_minimum_notice_minutes >= 0 AND rules_cancellation_cutoff_hours >= 0 AND rules_max_days_ahead >= 1 AND rules_slot_interval_minutes >= 5");

        migrationBuilder.CreateIndex(
            name: "ix_branch_blocked_times_branch_id_end_utc",
            table: "branch_blocked_times",
            columns: new[] { "branch_id", "end_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_branch_blocked_times_client_id_branch_id",
            table: "branch_blocked_times",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_branch_closures_branch_id_last_date",
            table: "branch_closures",
            columns: new[] { "branch_id", "last_date" });

        migrationBuilder.CreateIndex(
            name: "ix_branch_closures_client_id_branch_id",
            table: "branch_closures",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_branch_hours_client_id_branch_id",
            table: "branch_hours",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_special_hours_branch_id_date",
            table: "special_hours",
            columns: new[] { "branch_id", "date" });

        migrationBuilder.CreateIndex(
            name: "ix_special_hours_client_id_branch_id",
            table: "special_hours",
            columns: new[] { "client_id", "branch_id" });

        migrationBuilder.CreateIndex(
            name: "ix_staff_hours_client_id_staff_id",
            table: "staff_hours",
            columns: new[] { "client_id", "staff_id" });

        migrationBuilder.CreateIndex(
            name: "ix_staff_time_off_client_id_staff_id",
            table: "staff_time_off",
            columns: new[] { "client_id", "staff_id" });

        migrationBuilder.CreateIndex(
            name: "ix_staff_time_off_staff_id_end_utc",
            table: "staff_time_off",
            columns: new[] { "staff_id", "end_utc" });

        migrationBuilder.EnableClientIsolation("branch_hours");
        migrationBuilder.EnableClientIsolation("staff_hours");
        migrationBuilder.EnableClientIsolation("special_hours");
        migrationBuilder.EnableClientIsolation("branch_closures");
        migrationBuilder.EnableClientIsolation("branch_blocked_times");
        migrationBuilder.EnableClientIsolation("staff_time_off");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableClientIsolation("staff_time_off");
        migrationBuilder.DisableClientIsolation("branch_blocked_times");
        migrationBuilder.DisableClientIsolation("branch_closures");
        migrationBuilder.DisableClientIsolation("special_hours");
        migrationBuilder.DisableClientIsolation("staff_hours");
        migrationBuilder.DisableClientIsolation("branch_hours");

        migrationBuilder.DropTable(
            name: "branch_blocked_times");

        migrationBuilder.DropTable(
            name: "branch_closures");

        migrationBuilder.DropTable(
            name: "branch_hours");

        migrationBuilder.DropTable(
            name: "special_hours");

        migrationBuilder.DropTable(
            name: "staff_hours");

        migrationBuilder.DropTable(
            name: "staff_time_off");

        migrationBuilder.DropCheckConstraint(
            name: "ck_branches_rules",
            table: "branches");

        migrationBuilder.DropColumn(
            name: "has_own_hours",
            table: "staff");

        migrationBuilder.DropColumn(
            name: "rules_cancellation_cutoff_hours",
            table: "branches");

        migrationBuilder.DropColumn(
            name: "rules_max_days_ahead",
            table: "branches");

        migrationBuilder.DropColumn(
            name: "rules_minimum_notice_minutes",
            table: "branches");

        migrationBuilder.DropColumn(
            name: "rules_slot_interval_minutes",
            table: "branches");
    }
}
