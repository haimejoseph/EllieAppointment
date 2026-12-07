using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Availability;

/// <summary>
/// Owners work with every branch's schedule, branch managers only with their own branches'. Row-level security
/// separates clients, not branches, so these checks are the only thing keeping a manager to their branches.
/// </summary>
public sealed class BranchScheduleHandlerTests
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_sets_the_opening_hours_of_any_branch()
    {
        var result = await Handler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _setup.Schedule.BranchHours.Should().HaveCount(5).And.OnlyContain(row => row.BranchId == _setup.Cebu.Id && row.ClientId == _setup.ClientId);
        _setup.Audit.Entries.Should().Equal((_setup.ClientId, "schedule.hours_changed", "Changed the opening hours of Cebu.", _setup.Cebu.Id));
    }

    [Fact]
    public async Task Overlapping_hours_are_explained_and_not_saved()
    {
        WeeklyRange[] hours = [new(DayOfWeek.Monday, new TimeOfDayRange(540, 720)), new(DayOfWeek.Monday, new TimeOfDayRange(660, 1020))];

        (await Handler().SetOpeningHoursAsync(_setup.Makati.Id, hours, _cancellationToken)).Error.Should().Be("On Monday, 09:00-12:00 and 11:00-17:00 overlap.");

        _setup.Schedule.BranchHours.Should().BeEmpty();
    }

    [Fact]
    public async Task A_branch_manager_changes_only_their_own_branchs_hours_rules_and_blocked_time()
    {
        _setup.SignInAsManager();
        var rules = AppointmentRules.Default with { SlotIntervalMinutes = 15 };
        var tomorrow = ScheduleTestSetup.Today.AddDays(1);
        var block = new TimeBlockInput(ScheduleTestSetup.Local(tomorrow, 12), ScheduleTestSetup.Local(tomorrow, 13), "Meeting");

        (await Handler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().SetRulesAsync(_setup.Makati.Id, rules, _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().BlockTimeAsync(_setup.Makati.Id, block, _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().SetSpecialHoursAsync(_setup.Makati.Id, tomorrow, [new TimeOfDayRange(600, 900)], _cancellationToken)).Succeeded.Should().BeTrue();

        (await Handler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken)).Error.Should().Contain("not one of yours");
        (await Handler().SetRulesAsync(_setup.Cebu.Id, rules, _cancellationToken)).Error.Should().Contain("not one of yours");
        (await Handler().BlockTimeAsync(_setup.Cebu.Id, block, _cancellationToken)).Error.Should().Contain("not one of yours");
        (await Handler().SetSpecialHoursAsync(_setup.Cebu.Id, tomorrow, [new TimeOfDayRange(600, 900)], _cancellationToken)).Error.Should().Contain("not one of yours");

        _setup.Makati.Rules.Should().Be(rules);
        _setup.Cebu.Rules.Should().Be(AppointmentRules.Default);
        _setup.Schedule.BranchHours.Should().OnlyContain(row => row.BranchId == _setup.Makati.Id);
        _setup.Schedule.BlockedTimes.Should().OnlyContain(row => row.BranchId == _setup.Makati.Id);
        _setup.Schedule.SpecialHours.Should().OnlyContain(row => row.BranchId == _setup.Makati.Id);
    }

    [Fact]
    public async Task A_branch_manager_sees_only_their_own_branchs_schedule()
    {
        _setup.SignInAsManager();

        (await Handler().BranchesAsync(_cancellationToken)).Select(branch => branch.Name).Should().Equal("Makati");
        (await Handler().GetAsync(_setup.Makati.Id, _cancellationToken)).Should().NotBeNull();
        (await Handler().GetAsync(_setup.Cebu.Id, _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task The_owner_closes_every_branch_at_once()
    {
        var christmas = new DateOnly(2026, 12, 25);

        var result = await Handler().AddClosureAsync(new ClosureInput([_setup.Makati.Id, _setup.Cebu.Id], christmas, christmas, "Christmas"), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _setup.Schedule.Closures.Select(closure => closure.BranchId).Should().BeEquivalentTo([_setup.Makati.Id, _setup.Cebu.Id]);
        _setup.Audit.Entries.Should().Equal((_setup.ClientId, "schedule.closure_added", "Closed Makati, Cebu on 25 Dec 2026.", (Guid?)null));
    }

    [Fact]
    public async Task A_branch_manager_cannot_close_a_branch_they_do_not_manage()
    {
        _setup.SignInAsManager();
        var christmas = new DateOnly(2026, 12, 25);

        (await Handler().AddClosureAsync(new ClosureInput([_setup.Makati.Id, _setup.Cebu.Id], christmas, christmas, null), _cancellationToken)).Error.Should().Contain("only close your own branches");
        (await Handler().AddClosureAsync(new ClosureInput([_setup.Cebu.Id], christmas, christmas, null), _cancellationToken)).Succeeded.Should().BeFalse();
        _setup.Schedule.Closures.Should().BeEmpty();

        (await Handler().AddClosureAsync(new ClosureInput([_setup.Makati.Id], christmas, christmas.AddDays(1), null), _cancellationToken)).Succeeded.Should().BeTrue();
        _setup.Audit.Entries.Last().Summary.Should().Be("Closed Makati from 25 Dec 2026 to 26 Dec 2026.");
    }

    [Fact]
    public async Task A_branch_manager_cannot_remove_another_branchs_closed_days_or_blocked_time()
    {
        var christmas = new DateOnly(2026, 12, 25);
        var tomorrow = ScheduleTestSetup.Today.AddDays(1);
        await Handler().AddClosureAsync(new ClosureInput([_setup.Cebu.Id], christmas, christmas, null), _cancellationToken);
        await Handler().BlockTimeAsync(_setup.Cebu.Id, new TimeBlockInput(ScheduleTestSetup.Local(tomorrow, 12), ScheduleTestSetup.Local(tomorrow, 13), null), _cancellationToken);
        _setup.SignInAsManager();

        (await Handler().RemoveClosureAsync(_setup.Schedule.Closures.Single().Id, _cancellationToken)).Error.Should().Contain("not at one of your branches");
        (await Handler().RemoveBlockedTimeAsync(_setup.Schedule.BlockedTimes.Single().Id, _cancellationToken)).Error.Should().Contain("not at one of your branches");

        _setup.Schedule.Closures.Should().ContainSingle();
        _setup.Schedule.BlockedTimes.Should().ContainSingle();
    }

    [Fact]
    public async Task Closed_days_and_blocked_time_can_be_removed()
    {
        var christmas = new DateOnly(2026, 12, 25);
        var tomorrow = ScheduleTestSetup.Today.AddDays(1);
        await Handler().AddClosureAsync(new ClosureInput([_setup.Makati.Id], christmas, christmas, null), _cancellationToken);
        await Handler().BlockTimeAsync(_setup.Makati.Id, new TimeBlockInput(ScheduleTestSetup.Local(tomorrow, 12), ScheduleTestSetup.Local(tomorrow, 13), null), _cancellationToken);

        (await Handler().RemoveClosureAsync(_setup.Schedule.Closures.Single().Id, _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().RemoveBlockedTimeAsync(_setup.Schedule.BlockedTimes.Single().Id, _cancellationToken)).Succeeded.Should().BeTrue();

        _setup.Schedule.Closures.Should().BeEmpty();
        _setup.Schedule.BlockedTimes.Should().BeEmpty();
        _setup.Audit.Entries.Select(entry => entry.Summary).Should().EndWith(["Reopened Makati on 25 Dec 2026.", "Removed blocked time at Makati from 8 Dec 2026 12:00 to 8 Dec 2026 13:00."]);
    }

    [Fact]
    public async Task The_schedule_shows_what_is_coming_on_the_clients_clock()
    {
        var tomorrow = ScheduleTestSetup.Today.AddDays(1);
        await Handler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await Handler().AddClosureAsync(new ClosureInput([_setup.Makati.Id], new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 25), "Christmas"), _cancellationToken);
        await Handler().SetSpecialHoursAsync(_setup.Makati.Id, new DateOnly(2026, 12, 24), [new TimeOfDayRange(540, 720)], _cancellationToken);
        await Handler().BlockTimeAsync(_setup.Makati.Id, new TimeBlockInput(ScheduleTestSetup.Local(tomorrow, 12), ScheduleTestSetup.Local(tomorrow, 13, 30), "Meeting"), _cancellationToken);

        var view = (await Handler().GetAsync(_setup.Makati.Id, _cancellationToken))!;

        view.TimeZone.Should().Be("Asia/Manila");
        view.Today.Should().Be(ScheduleTestSetup.Today);
        view.OpeningHours.Should().HaveCount(5);
        view.Rules.Should().Be(AppointmentRules.Default);
        view.Closures.Should().ContainSingle().Which.Reason.Should().Be("Christmas");
        view.SpecialHours.Should().ContainSingle().Which.Hours.Should().Equal(new TimeOfDayRange(540, 720));
        view.BlockedTimes.Should().ContainSingle().Which.Should().Match<TimeBlockView>(blocked =>
            blocked.Start == ScheduleTestSetup.Local(tomorrow, 12) && blocked.End == ScheduleTestSetup.Local(tomorrow, 13, 30) && blocked.Reason == "Meeting");
    }

    [Fact]
    public async Task Closures_with_the_last_day_first_are_refused()
    {
        var result = await Handler().AddClosureAsync(new ClosureInput([_setup.Makati.Id], new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 25), null), _cancellationToken);

        result.Error.Should().Contain("last day cannot be before the first");
    }

    [Fact]
    public async Task A_branch_manager_previews_slots_only_at_their_own_branches()
    {
        await Handler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await Handler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        _setup.SignInAsManager();
        var tomorrow = ScheduleTestSetup.Today.AddDays(1);

        (await Handler().PreviewSlotsAsync(new SlotQuery(_setup.Makati.Id, _setup.Haircut.Id, null, tomorrow, tomorrow), _cancellationToken)).Value.Should().NotBeEmpty();
        (await Handler().PreviewSlotsAsync(new SlotQuery(_setup.Cebu.Id, _setup.Haircut.Id, null, tomorrow, tomorrow), _cancellationToken)).Error.Should().Contain("not one of yours");
        (await Handler().PreviewChoicesAsync(_setup.Makati.Id, _cancellationToken)).Should().NotBeEmpty();
        (await Handler().PreviewChoicesAsync(_setup.Cebu.Id, _cancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task Without_a_signed_in_admin_nothing_is_shown_or_changed()
    {
        _setup.CurrentAdmin.Admin = null;

        (await Handler().BranchesAsync(_cancellationToken)).Should().BeEmpty();
        (await Handler().GetAsync(_setup.Makati.Id, _cancellationToken)).Should().BeNull();
        (await Handler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken)).Succeeded.Should().BeFalse();
        _setup.Schedule.BranchHours.Should().BeEmpty();
    }

    private BranchScheduleHandler Handler() => _setup.BranchHandler();
}
