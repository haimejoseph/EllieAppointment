using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Availability;

/// <summary>Staff hours and time off follow the same branch access as the staff themselves.</summary>
public sealed class StaffScheduleHandlerTests
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tomorrow = ScheduleTestSetup.Today.AddDays(1);

    [Fact]
    public async Task The_owner_gives_staff_their_own_hours_and_puts_them_back_on_branch_hours()
    {
        (await Handler().SetHoursAsync(_setup.Ben.Id, ScheduleTestSetup.Weekdays(10, 14), _cancellationToken)).Succeeded.Should().BeTrue();
        _setup.Ben.HasOwnHours.Should().BeTrue();
        _setup.Schedule.StaffHours.Should().HaveCount(5);

        (await Handler().SetHoursAsync(_setup.Ben.Id, null, _cancellationToken)).Succeeded.Should().BeTrue();
        _setup.Ben.HasOwnHours.Should().BeFalse();
        _setup.Schedule.StaffHours.Should().BeEmpty();
        _setup.Audit.Entries.Select(entry => entry.Summary).Should().Equal("Changed the working hours of Ben.", "Ben now works whenever the branch is open.");
    }

    [Fact]
    public async Task Own_hours_must_not_overlap_or_be_empty()
    {
        WeeklyRange[] overlapping = [new(DayOfWeek.Monday, new TimeOfDayRange(540, 720)), new(DayOfWeek.Monday, new TimeOfDayRange(700, 900))];

        (await Handler().SetHoursAsync(_setup.Ana.Id, overlapping, _cancellationToken)).Error.Should().Contain("overlap");
        (await Handler().SetHoursAsync(_setup.Ana.Id, [], _cancellationToken)).Error.Should().Contain("at least one time range");
        _setup.Ana.HasOwnHours.Should().BeFalse();
    }

    [Fact]
    public async Task A_branch_manager_changes_hours_and_time_off_only_for_their_branchs_staff()
    {
        _setup.SignInAsManager();
        var timeOff = new TimeBlockInput(ScheduleTestSetup.Local(_tomorrow, 9), ScheduleTestSetup.Local(_tomorrow, 12), "Dentist");

        (await Handler().SetHoursAsync(_setup.Ana.Id, ScheduleTestSetup.Weekdays(9, 12), _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().AddTimeOffAsync(_setup.Ana.Id, timeOff, _cancellationToken)).Succeeded.Should().BeTrue();

        (await Handler().SetHoursAsync(_setup.Ben.Id, ScheduleTestSetup.Weekdays(9, 12), _cancellationToken)).Error.Should().Contain("not at one of your branches");
        (await Handler().AddTimeOffAsync(_setup.Ben.Id, timeOff, _cancellationToken)).Error.Should().Contain("not at one of your branches");
        (await Handler().GetAsync(_setup.Ben.Id, _cancellationToken)).Should().BeNull();

        _setup.Ben.HasOwnHours.Should().BeFalse();
        _setup.Schedule.TimeOff.Should().ContainSingle().Which.StaffId.Should().Be(_setup.Ana.Id);
    }

    [Fact]
    public async Task A_branch_manager_cannot_remove_time_off_of_another_branchs_staff()
    {
        await Handler().AddTimeOffAsync(_setup.Ben.Id, new TimeBlockInput(ScheduleTestSetup.Local(_tomorrow, 9), ScheduleTestSetup.Local(_tomorrow, 12), null), _cancellationToken);
        _setup.SignInAsManager();

        (await Handler().RemoveTimeOffAsync(_setup.Schedule.TimeOff.Single().Id, _cancellationToken)).Error.Should().Contain("not for staff at one of your branches");

        _setup.Schedule.TimeOff.Should().ContainSingle();
    }

    [Fact]
    public async Task Time_off_is_shown_on_the_clients_clock_and_can_be_removed()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await Handler().AddTimeOffAsync(_setup.Ana.Id, new TimeBlockInput(ScheduleTestSetup.Local(_tomorrow, 0), ScheduleTestSetup.Local(_tomorrow.AddDays(2), 0), "Vacation"), _cancellationToken);

        var view = (await Handler().GetAsync(_setup.Ana.Id, _cancellationToken))!;

        view.Should().Match<StaffScheduleView>(staff => staff.Name == "Ana" && staff.BranchName == "Makati" && staff.OwnHours == null && staff.BranchHours.Count == 5);
        view.TimeOff.Should().ContainSingle().Which.Should().Match<TimeBlockView>(timeOff =>
            timeOff.Start == ScheduleTestSetup.Local(_tomorrow, 0) && timeOff.End == ScheduleTestSetup.Local(_tomorrow.AddDays(2), 0) && timeOff.Reason == "Vacation");

        (await Handler().RemoveTimeOffAsync(view.TimeOff[0].Id, _cancellationToken)).Succeeded.Should().BeTrue();
        _setup.Schedule.TimeOff.Should().BeEmpty();
        _setup.Audit.Entries.Select(entry => entry.Action).Should().Equal("schedule.hours_changed", "staff.time_off_added", "staff.time_off_removed");
    }

    private StaffScheduleHandler Handler() => _setup.StaffHandler();
}
