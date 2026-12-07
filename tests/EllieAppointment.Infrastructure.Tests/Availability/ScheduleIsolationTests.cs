using EllieAppointment.Domain.Availability;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Availability;

/// <summary>
/// Isolation tests for <see cref="BranchHours"/>, <see cref="StaffHours"/>, <see cref="SpecialHours"/>,
/// <see cref="BranchClosure"/>, <see cref="BranchBlockedTime"/>, and <see cref="StaffTimeOff"/>: the query filters,
/// row-level security, the client-carrying foreign keys, and the range checks.
/// </summary>
public sealed class ScheduleIsolationTests(PostgresFixture postgres)
{
    private static readonly string[] _tables = ["branch_hours", "staff_hours", "special_hours", "branch_closures", "branch_blocked_times", "staff_time_off"];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_sees_only_its_own_schedule()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await AddScheduleAsync(data, clientA.Id);
        await AddScheduleAsync(data, clientB.Id);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.BranchHours.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.StaffHours.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.SpecialHours.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.BranchClosures.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.BranchBlockedTimes.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.StaffTimeOff.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<Guid>(context, $"SELECT DISTINCT client_id FROM {table}", _cancellationToken)).Should().Equal([clientA.Id], table);
        }
    }

    [Fact]
    public async Task Without_a_client_nothing_is_visible()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await AddScheduleAsync(data, client.Id);

        await using var context = await data.ForClientAsync(null, _cancellationToken);

        (await context.BranchHours.AnyAsync(_cancellationToken)).Should().BeFalse();
        (await context.StaffTimeOff.AnyAsync(_cancellationToken)).Should().BeFalse();
        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<long>(context, $"SELECT count(*) FROM {table}", _cancellationToken)).Should().Equal([0L], table);
        }
    }

    [Fact]
    public async Task Rows_for_another_client_are_rejected_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var scheduleB = await AddScheduleAsync(data, clientB.Id);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        var insert = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO branch_hours (id, client_id, branch_id, day, start_minute, end_minute) VALUES ({Guid.CreateVersion7()}, {clientB.Id}, {scheduleB.BranchId}, 1, 540, 1020)",
            _cancellationToken);

        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
        (await context.Database.ExecuteSqlAsync($"UPDATE branch_hours SET end_minute = 1440 WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
        (await context.Database.ExecuteSqlAsync($"DELETE FROM staff_time_off WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
        (await context.Database.ExecuteSqlAsync($"DELETE FROM branch_closures WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task A_row_pointing_at_another_clients_branch_or_staff_is_refused_even_by_the_system_role()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var b = await AddScheduleAsync(data, clientB.Id);
        var a = clientA.Id;
        var now = DataAccess.Now;

        // Each row belongs to client A but points at client B's branch or staff member.
        FormattableString[] crossRows =
        [
            $"INSERT INTO branch_hours (id, client_id, branch_id, day, start_minute, end_minute) VALUES ({Guid.CreateVersion7()}, {a}, {b.BranchId}, 1, 540, 1020)",
            $"INSERT INTO staff_hours (id, client_id, staff_id, day, start_minute, end_minute) VALUES ({Guid.CreateVersion7()}, {a}, {b.StaffId}, 1, 540, 1020)",
            $"INSERT INTO special_hours (id, client_id, branch_id, date, start_minute, end_minute) VALUES ({Guid.CreateVersion7()}, {a}, {b.BranchId}, {new DateOnly(2026, 12, 24)}, 540, 1020)",
            $"INSERT INTO branch_closures (id, client_id, branch_id, first_date, last_date, created_utc) VALUES ({Guid.CreateVersion7()}, {a}, {b.BranchId}, {new DateOnly(2026, 12, 25)}, {new DateOnly(2026, 12, 25)}, {now})",
            $"INSERT INTO branch_blocked_times (id, client_id, branch_id, start_utc, end_utc, created_utc) VALUES ({Guid.CreateVersion7()}, {a}, {b.BranchId}, {now}, {now.AddHours(1)}, {now})",
            $"INSERT INTO staff_time_off (id, client_id, staff_id, start_utc, end_utc, created_utc) VALUES ({Guid.CreateVersion7()}, {a}, {b.StaffId}, {now}, {now.AddHours(1)}, {now})",
        ];

        foreach (var sql in crossRows)
        {
            await using var system = await data.SystemAsync(_cancellationToken);
            var insert = () => system.Database.ExecuteSqlAsync(sql, _cancellationToken);
            (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation, sql.Format);
        }
    }

    [Fact]
    public async Task Ranges_that_end_before_they_start_are_refused_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await AddScheduleAsync(data, client.Id);
        var now = DataAccess.Now;

        FormattableString[] badRows =
        [
            $"INSERT INTO branch_hours (id, client_id, branch_id, day, start_minute, end_minute) VALUES ({Guid.CreateVersion7()}, {client.Id}, {saved.BranchId}, 1, 1020, 540)",
            $"INSERT INTO staff_hours (id, client_id, staff_id, day, start_minute, end_minute) VALUES ({Guid.CreateVersion7()}, {client.Id}, {saved.StaffId}, 1, 0, 1500)",
            $"INSERT INTO branch_closures (id, client_id, branch_id, first_date, last_date, created_utc) VALUES ({Guid.CreateVersion7()}, {client.Id}, {saved.BranchId}, {new DateOnly(2026, 12, 26)}, {new DateOnly(2026, 12, 25)}, {now})",
            $"INSERT INTO staff_time_off (id, client_id, staff_id, start_utc, end_utc, created_utc) VALUES ({Guid.CreateVersion7()}, {client.Id}, {saved.StaffId}, {now}, {now}, {now})",
            $"UPDATE branches SET rules_slot_interval_minutes = 0 WHERE id = {saved.BranchId}",
        ];

        foreach (var sql in badRows)
        {
            await using var system = await data.SystemAsync(_cancellationToken);
            var change = () => system.Database.ExecuteSqlAsync(sql, _cancellationToken);
            (await change.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.CheckViolation, sql.Format);
        }
    }

    internal sealed record SavedSchedule(Guid BranchId, Guid StaffId, Guid ServiceId);

    /// <summary>
    /// A service and staff member at the client's Main branch, with one row in every schedule table (dates in
    /// December 2026), saved through system access.
    /// </summary>
    internal static async Task<SavedSchedule> AddScheduleAsync(DataAccess data, Guid clientId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var catalog = await CatalogIsolationTests.AddCatalogAsync(data, clientId);
        await using var system = await data.SystemAsync(cancellationToken);
        var branch = await system.Branches.SingleAsync(candidate => candidate.Id == catalog.BranchId, cancellationToken);
        var member = await system.Staff.SingleAsync(candidate => candidate.Id == catalog.StaffId, cancellationToken);
        var schedule = new ClientSchedule(clientId, "Asia/Manila", [branch], [member], [], [], [], [], [], []);
        var day = new DateOnly(2026, 12, 10);
        var now = DataAccess.Now;

        Succeed(schedule.SetOpeningHours(branch.Id, WeeklyHours.From([new(DayOfWeek.Monday, new TimeOfDayRange(540, 1020))]), now));
        Succeed(schedule.SetStaffHours(member.Id, WeeklyHours.From([new(DayOfWeek.Monday, new TimeOfDayRange(600, 900))]), now));
        Succeed(schedule.SetSpecialHours(branch.Id, day, [new TimeOfDayRange(600, 900)], now));
        Succeed(schedule.CloseBranches([branch.Id], new DateRange(day.AddDays(1), day.AddDays(1)), "Holiday", now));
        Succeed(schedule.BlockTime(branch.Id, day.ToDateTime(new TimeOnly(12, 0)), day.ToDateTime(new TimeOnly(13, 0)), "Meeting", now));
        Succeed(schedule.AddTimeOff(member.Id, day.ToDateTime(new TimeOnly(14, 0)), day.ToDateTime(new TimeOnly(17, 0)), "Dentist", now));
        system.AddRange(schedule.Added);
        await system.SaveChangesAsync(cancellationToken);
        return new SavedSchedule(branch.Id, member.Id, catalog.ServiceId);

        static void Succeed(Domain.Result result) => result.Succeeded.Should().BeTrue(result.Error);
    }
}
