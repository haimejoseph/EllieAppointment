using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>
/// Blocked time, closed days, and time off over appointments, with in-memory stores: Makati is open 09:00-17:00 on
/// weekdays, where Juan has a haircut with Ana on Tuesday 8 December at 10:00. Now is Monday 7 December 2026, 10:00
/// in Manila. Mark manages Makati.
/// </summary>
public sealed class AppointmentConflictsTests : IAsyncLifetime
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tuesday = ScheduleTestSetup.Today.AddDays(1);
    private Guid _juanId;

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(13, 17), _cancellationToken);
        var booked = await _setup.AppointmentsHandler().BookAsync(
            new NewAppointmentInput(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, Local(10), "Juan dela Cruz", "juan@example.com", "0917 123 4567", null),
            _cancellationToken);
        _juanId = booked.Value;
        _setup.Emails.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Blocked_time_over_an_appointment_is_refused_and_lists_it()
    {
        var block = new TimeBlockInput(Local(9), Local(12), "Training");

        var refused = await _setup.BranchHandler().BlockTimeAsync(_setup.Makati.Id, block, _cancellationToken);

        refused.Error.Should().Be("This blocked time overlaps 1 appointment: Tue 8 Dec 10:00, Haircut with Ana for Juan dela Cruz. Change or cancel it first.");
        (await _setup.BranchHandler().GetAsync(_setup.Makati.Id, _cancellationToken))!.BlockedTimes.Should().BeEmpty();
        var conflicts = (await _setup.BranchHandler().BlockedTimeConflictsAsync(_setup.Makati.Id, block, _cancellationToken))!;
        conflicts.Appointments.Should().ContainSingle().Which.Id.Should().Be(_juanId);
        (await _setup.BranchHandler().BlockTimeAsync(_setup.Makati.Id, new TimeBlockInput(Local(11), Local(12), null), _cancellationToken)).Succeeded
            .Should().BeTrue("the haircut ends at 11:00");
    }

    [Fact]
    public async Task After_the_appointment_is_cancelled_the_time_can_be_blocked_and_the_suggested_times_miss_it()
    {
        var block = new TimeBlockInput(Local(9), Local(12), "Training");
        var conflicts = (await _setup.BranchHandler().BlockedTimeConflictsAsync(_setup.Makati.Id, block, _cancellationToken))!;

        (await _setup.AppointmentsHandler().CancelAsync(_juanId, suggestTimes: true, _cancellationToken, conflicts.Range)).Succeeded.Should().BeTrue();
        (await _setup.BranchHandler().BlockTimeAsync(_setup.Makati.Id, block, _cancellationToken)).Succeeded.Should().BeTrue();

        _setup.Emails.To("juan@example.com").Should().ContainSingle().Which.TextBody.Should()
            .Contain("Tuesday, 8 December 2026 at 12:00 PM").And.NotContain("Tuesday, 8 December 2026 at 9:00 AM");
    }

    [Fact]
    public async Task A_hold_waiting_for_its_code_counts_until_it_expires()
    {
        await _setup.AppointmentsHandler().CancelAsync(_juanId, suggestTimes: false, _cancellationToken);
        var requests = new AppointmentRequestHandler(_setup.Slots(), _setup.Appointments, _setup.Catalog, _setup.Alerts, _setup.Emails, new AppointmentSettings(), _setup.Clock);
        var held = await requests.HoldAsync(
            new AppointmentRequest(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, LocalTimes.ToUtc(LocalTimes.Zone("Asia/Manila"), Local(14)), "Maria", "maria@example.com", "0917 123 4567", null, AcceptedPrivacyNotice: true, Honeypot: null),
            _cancellationToken);
        held.Succeeded.Should().BeTrue(held.Error);
        var block = new TimeBlockInput(Local(13), Local(17), null);

        (await _setup.BranchHandler().BlockTimeAsync(_setup.Makati.Id, block, _cancellationToken)).Error.Should().Contain("for Maria");

        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(11);
        (await _setup.BranchHandler().BlockTimeAsync(_setup.Makati.Id, block, _cancellationToken)).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Closed_days_over_an_appointment_are_refused_for_every_branch_asked()
    {
        var refused = await _setup.BranchHandler().AddClosureAsync(new ClosureInput([_setup.Makati.Id, _setup.Cebu.Id], _tuesday, _tuesday.AddDays(1), "Typhoon"), _cancellationToken);

        refused.Error.Should().StartWith("These closed days overlap 1 appointment: Tue 8 Dec 10:00");
        (await _setup.BranchHandler().AddClosureAsync(new ClosureInput([_setup.Cebu.Id], _tuesday, _tuesday, "Typhoon"), _cancellationToken)).Succeeded.Should().BeTrue();
        (await _setup.BranchHandler().AddClosureAsync(new ClosureInput([_setup.Makati.Id], _tuesday.AddDays(1), _tuesday.AddDays(1), null), _cancellationToken)).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Time_off_is_refused_only_over_the_staff_members_own_appointments()
    {
        var day = new TimeBlockInput(Local(0), _tuesday.AddDays(1).ToDateTime(TimeOnly.MinValue), "Sick");

        (await _setup.StaffHandler().AddTimeOffAsync(_setup.Ana.Id, day, _cancellationToken)).Error.Should().StartWith("This time off overlaps 1 appointment");
        (await _setup.StaffHandler().TimeOffConflictsAsync(_setup.Ana.Id, day, _cancellationToken))!.Appointments.Should().ContainSingle();
        (await _setup.StaffHandler().AddTimeOffAsync(_setup.Cara.Id, day, _cancellationToken)).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task A_branch_manager_sees_no_conflicts_at_other_branches()
    {
        _setup.SignInAsManager();
        var block = new TimeBlockInput(Local(13), Local(14), null);

        (await _setup.BranchHandler().BlockedTimeConflictsAsync(_setup.Cebu.Id, block, _cancellationToken)).Should().BeNull();
        (await _setup.BranchHandler().ClosureConflictsAsync(new ClosureInput([_setup.Cebu.Id], _tuesday, _tuesday, null), _cancellationToken)).Should().BeNull();
        (await _setup.StaffHandler().TimeOffConflictsAsync(_setup.Ben.Id, block, _cancellationToken)).Should().BeNull();
        (await _setup.BranchHandler().BlockedTimeConflictsAsync(_setup.Makati.Id, new TimeBlockInput(Local(9), Local(12), null), _cancellationToken))!.Appointments.Should().ContainSingle();
    }

    private DateTime Local(int hour) => ScheduleTestSetup.Local(_tuesday, hour);
}
