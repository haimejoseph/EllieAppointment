using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Infrastructure.Availability;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Availability;

/// <summary>The schedule is loaded and saved inside one client's data, without entries that have ended.</summary>
public sealed class ScheduleStoreTests(PostgresFixture postgres)
{
    // Wednesday 2 December 2026, 09:00 in Manila.
    private static readonly DateTimeOffset _now = DataAccess.Now;
    private static readonly DateOnly _today = new(2026, 12, 2);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Hours_rules_and_time_off_are_saved_for_the_current_client_and_read_back()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var other = await data.CreateClientAsync(_cancellationToken);
        var catalog = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var store = Store(data, client.Id);
        var rules = new AppointmentRules(30, 12, 90, 15);

        var saved = await store.UpdateAsync(schedule =>
        {
            schedule.SetOpeningHours(catalog.BranchId, WeeklyHours.From([new(DayOfWeek.Monday, new TimeOfDayRange(540, 720)), new(DayOfWeek.Monday, new TimeOfDayRange(780, 1020))]), _now);
            schedule.SetRules(catalog.BranchId, rules);
            schedule.SetStaffHours(catalog.StaffId, WeeklyHours.From([new(DayOfWeek.Tuesday, new TimeOfDayRange(600, 900))]), _now);
            schedule.SetSpecialHours(catalog.BranchId, _today.AddDays(20), [new TimeOfDayRange(600, 840)], _now);
            schedule.CloseBranches([catalog.BranchId], new DateRange(_today.AddDays(23), _today.AddDays(24)), "Christmas", _now);
            schedule.BlockTime(catalog.BranchId, _today.ToDateTime(new TimeOnly(15, 0)), _today.ToDateTime(new TimeOnly(16, 0)), "Meeting", _now);
            return schedule.AddTimeOff(catalog.StaffId, _today.AddDays(1).ToDateTime(TimeOnly.MinValue), _today.AddDays(3).ToDateTime(TimeOnly.MinValue), "Leave", _now);
        }, _cancellationToken);

        saved.Succeeded.Should().BeTrue(saved.Error);
        var loaded = (await Store(data, client.Id).LoadAsync(_cancellationToken))!;
        loaded.Zone.Id.Should().Be("Asia/Manila");
        loaded.OpeningHours(catalog.BranchId).On(DayOfWeek.Monday).Should().Equal(new TimeOfDayRange(540, 720), new TimeOfDayRange(780, 1020));
        loaded.FindBranch(catalog.BranchId)!.Rules.Should().Be(rules);
        loaded.OwnHoursOf(catalog.StaffId)!.On(DayOfWeek.Tuesday).Should().Equal(new TimeOfDayRange(600, 900));
        loaded.SpecialHoursOf(catalog.BranchId).Keys.Should().Equal(_today.AddDays(20));
        loaded.ClosuresOf(catalog.BranchId).Should().ContainSingle().Which.Reason.Should().Be("Christmas");
        loaded.BlockedTimesOf(catalog.BranchId).Should().ContainSingle().Which.StartUtc.Should().Be(new DateTimeOffset(2026, 12, 2, 7, 0, 0, TimeSpan.Zero));
        loaded.TimeOffOf(catalog.StaffId).Should().ContainSingle().Which.Reason.Should().Be("Leave");

        var otherSchedule = (await Store(data, other.Id).LoadAsync(_cancellationToken))!;
        otherSchedule.FindBranch(catalog.BranchId).Should().BeNull();
        otherSchedule.FindStaff(catalog.StaffId).Should().BeNull();
    }

    [Fact]
    public async Task Replacing_hours_deletes_the_old_rows()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await ScheduleIsolationTests.AddScheduleAsync(data, client.Id);
        var store = Store(data, client.Id);

        (await store.UpdateAsync(schedule => schedule.SetOpeningHours(saved.BranchId, WeeklyHours.None, _now), _cancellationToken)).Succeeded.Should().BeTrue();
        (await store.UpdateAsync(schedule => schedule.SetStaffHours(saved.StaffId, null, _now), _cancellationToken)).Succeeded.Should().BeTrue();

        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.BranchHours.CountAsync(row => row.ClientId == client.Id, _cancellationToken)).Should().Be(0);
        (await system.StaffHours.CountAsync(row => row.ClientId == client.Id, _cancellationToken)).Should().Be(0);
        (await system.Staff.SingleAsync(member => member.Id == saved.StaffId, _cancellationToken)).HasOwnHours.Should().BeFalse();
    }

    [Fact]
    public async Task Entries_that_have_ended_are_not_loaded()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await ScheduleIsolationTests.AddScheduleAsync(data, client.Id);
        var later = new DateTimeOffset(2026, 12, 11, 2, 0, 0, TimeSpan.Zero);

        // 11 December, 10:00 in Manila: the 10 December entries are over, the closure on 11 December is today.
        var loaded = (await Store(data, client.Id, later).LoadAsync(_cancellationToken))!;

        loaded.BlockedTimesOf(saved.BranchId).Should().BeEmpty();
        loaded.TimeOffOf(saved.StaffId).Should().BeEmpty();
        loaded.ClosuresOf(saved.BranchId).Should().ContainSingle();
        loaded.SpecialHoursOf(saved.BranchId).Keys.Should().Equal([new DateOnly(2026, 12, 10)], "yesterday's hours are kept for buffers that reach past midnight");

        var muchLater = (await Store(data, client.Id, later.AddDays(5)).LoadAsync(_cancellationToken))!;
        muchLater.ClosuresOf(saved.BranchId).Should().BeEmpty();
        muchLater.SpecialHoursOf(saved.BranchId).Should().BeEmpty();
        muchLater.OpeningHours(saved.BranchId).IsEmpty.Should().BeFalse("weekly hours never end");
    }

    [Fact]
    public async Task Branches_saved_before_rules_existed_get_the_default_rules()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var branchId = Guid.CreateVersion7();
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            await system.Database.ExecuteSqlAsync(
                $"INSERT INTO branches (id, client_id, name, slug, is_active, created_utc) VALUES ({branchId}, {client.Id}, 'Old branch', 'old', true, {_now})",
                _cancellationToken);
        }

        var loaded = (await Store(data, client.Id).LoadAsync(_cancellationToken))!;

        loaded.FindBranch(branchId)!.Rules.Should().Be(AppointmentRules.Default);
    }

    [Fact]
    public async Task A_refused_change_saves_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var catalog = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var store = Store(data, client.Id);

        var refused = await store.UpdateAsync(schedule =>
        {
            schedule.SetOpeningHours(catalog.BranchId, WeeklyHours.From([new(DayOfWeek.Monday, new TimeOfDayRange(540, 1020))]), _now);
            return Result.Failure("No.");
        }, _cancellationToken);

        refused.Error.Should().Be("No.");
        (await store.LoadAsync(_cancellationToken))!.OpeningHours(catalog.BranchId).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task Without_a_client_nothing_is_loaded_or_changed()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await ScheduleIsolationTests.AddScheduleAsync(data, client.Id);
        var store = Store(data, null);

        (await store.LoadAsync(_cancellationToken)).Should().BeNull();
        (await store.UpdateAsync(_ => Result.Success, _cancellationToken)).Succeeded.Should().BeFalse();
    }

    private static ScheduleStore Store(DataAccess data, Guid? clientId, DateTimeOffset? now = null) =>
        new(data.ForClient<IDbContextFactory<AppDbContext>>(clientId), new FixedTimeProvider(now ?? _now));
}
