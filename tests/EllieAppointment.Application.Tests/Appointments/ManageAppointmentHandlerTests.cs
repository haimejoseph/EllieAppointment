using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>
/// A customer's own changes through the private link, over in-memory stores: Makati is open 09:00-17:00 on weekdays
/// with the default rules (24-hour cutoff, 2 hours' notice, a start every 30 minutes). Juan has a haircut with Ana on
/// Wednesday 9 December at 10:00. Now is Monday 7 December 2026, 10:00 in Manila.
/// </summary>
public sealed class ManageAppointmentHandlerTests : IAsyncLifetime
{
    private static readonly TimeZoneInfo _manila = LocalTimes.Zone("Asia/Manila");
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _wednesday = ScheduleTestSetup.Today.AddDays(2);
    private string _token = "";
    private Guid _appointmentId;

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        _appointmentId = (await BookAsync(10, "juan@example.com")).Value;
        _token = _setup.Emails.To("juan@example.com").Single().TextBody.Split("/my-appointment/")[1].Split('\n')[0].Trim();
        _setup.Emails.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_link_shows_until_when_the_customer_can_change_online()
    {
        var found = (await Handler().FindAsync(_token, _cancellationToken))!;

        found.Should().BeEquivalentTo(new { CanChange = true, CutoffHours = 24, ChangeDeadline = Local(_wednesday.AddDays(-1), 10) });
        found.Appointment.LocalStart.Should().Be(Local(_wednesday, 10));

        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(-1), 10).AddMinutes(1);
        (await Handler().FindAsync(_token, _cancellationToken))!.CanChange.Should().BeFalse();
        (await Handler().FreeTimesAsync(_token, null, _cancellationToken)).Error.Should().Be(ManageAppointmentHandler.NotOnline);
    }

    [Fact]
    public async Task The_free_times_are_the_staff_members_with_the_appointments_own_time_included()
    {
        await BookAsync(12, "maria@example.com");

        var times = (await Handler().FreeTimesAsync(_token, null, _cancellationToken)).Value!.Slots
            .Where(slot => DateOnly.FromDateTime(slot.LocalStart) == _wednesday)
            .Select(slot => slot.LocalStart.Hour * 100 + slot.LocalStart.Minute)
            .ToList();

        times.Should().Contain([1000, 1030, 1100, 1300]).And.NotContain([1130, 1200, 1230], "Maria has Ana from 12:00 to 13:00");
    }

    [Fact]
    public async Task A_move_checks_the_time_again_and_emails_the_customer_and_the_branch()
    {
        (await Handler().MoveAsync(_token, Local(_wednesday, 14, 10), _cancellationToken)).Error.Should().Be(ManageAppointmentHandler.TimeNotFree, "starts are every 30 minutes");
        (await Handler().MoveAsync(_token, Local(_wednesday, 8), _cancellationToken)).Error.Should().Be(ManageAppointmentHandler.TimeNotFree);
        (await Handler().MoveAsync(_token, Local(ScheduleTestSetup.Today, 11), _cancellationToken)).Error.Should().Be(ManageAppointmentHandler.TimeNotFree, "2 hours' notice");

        (await Handler().MoveAsync(_token, Local(_wednesday, 10, 30), _cancellationToken)).Succeeded.Should().BeTrue("its own old time does not count as busy");

        var appointment = _setup.Appointments.Appointments.Single(candidate => candidate.Id == _appointmentId);
        appointment.StartUtc.Should().Be(Utc(_wednesday, 10, 30));
        appointment.StaffId.Should().Be(_setup.Ana.Id);
        _setup.Emails.To("juan@example.com").Should().ContainSingle().Which.TextBody.Should().Contain("as you asked").And.Contain("10:30 AM");
        _setup.Emails.To(FakeAlertRecipients.Owner).Should().ContainSingle().Which.Subject.Should().StartWith("Changed: Haircut now on");
    }

    [Fact]
    public async Task A_move_keeps_the_booked_length()
    {
        _setup.Haircut.SetDuration(120);

        (await Handler().MoveAsync(_token, Local(_wednesday, 15), _cancellationToken)).Succeeded.Should().BeTrue("an hour still fits before 17:00");

        var appointment = _setup.Appointments.Appointments.Single(candidate => candidate.Id == _appointmentId);
        (appointment.EndUtc - appointment.StartUtc).Should().Be(TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task A_move_that_loses_a_race_keeps_the_old_time_and_sends_nothing()
    {
        _setup.Appointments.RaceLostFor.Add(_setup.Ana.Id);

        (await Handler().MoveAsync(_token, Local(_wednesday, 14), _cancellationToken)).Error.Should().Be(IAppointmentStore.TimeTaken);

        _setup.Appointments.Appointments.Single(candidate => candidate.Id == _appointmentId).StartUtc.Should().Be(Utc(_wednesday, 10));
        _setup.Emails.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_cancel_frees_the_time_and_emails_the_customer_and_the_branch()
    {
        (await Handler().CancelAsync(_token, _cancellationToken)).Succeeded.Should().BeTrue();

        var appointment = _setup.Appointments.Appointments.Single(candidate => candidate.Id == _appointmentId);
        appointment.Status.Should().Be(AppointmentStatus.Cancelled);
        appointment.CancelledBy.Should().Be(CancelledBy.Customer);
        _setup.Emails.To("juan@example.com").Should().ContainSingle().Which.TextBody.Should().Contain("as you asked");
        _setup.Emails.To(FakeAlertRecipients.Owner).Should().ContainSingle().Which.TextBody.Should().Contain("cancelled their appointment");
        (await Handler().CancelAsync(_token, _cancellationToken)).Error.Should().Be("This appointment can no longer be changed.");
        (await Handler().MoveAsync(_token, Local(_wednesday, 14), _cancellationToken)).Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Nothing_changes_online_after_the_cutoff()
    {
        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(-1), 10).AddMinutes(1);

        (await Handler().CancelAsync(_token, _cancellationToken)).Error.Should().StartWith("Appointments can be changed online until 24 hours before they start");
        (await Handler().MoveAsync(_token, Local(_wednesday, 14), _cancellationToken)).Error.Should().StartWith("Appointments can be changed online until 24 hours before they start");
        _setup.Appointments.Appointments.Single(candidate => candidate.Id == _appointmentId).Status.Should().Be(AppointmentStatus.Confirmed);
        _setup.Emails.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task An_unknown_link_changes_nothing()
    {
        (await Handler().CancelAsync(Secrets.NewToken(), _cancellationToken)).Error.Should().Be(ManageAppointmentHandler.LinkNotValid);
        (await Handler().MoveAsync(null, Local(_wednesday, 14), _cancellationToken)).Error.Should().Be(ManageAppointmentHandler.LinkNotValid);
        (await Handler().FreeTimesAsync("x", null, _cancellationToken)).Error.Should().Be(ManageAppointmentHandler.LinkNotValid);
    }

    private ManageAppointmentHandler Handler() => _setup.ManageHandler();

    private static DateTime Local(DateOnly date, int hour, int minute = 0) => ScheduleTestSetup.Local(date, hour, minute);

    private static DateTimeOffset Utc(DateOnly date, int hour, int minute = 0) => LocalTimes.ToUtc(_manila, date, hour * 60 + minute);

    private Task<Domain.Result<Guid>> BookAsync(int hour, string email) =>
        _setup.AppointmentsHandler().BookAsync(
            new NewAppointmentInput(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, Local(_wednesday, hour), "Juan dela Cruz", email, "0917 123 4567", null),
            _cancellationToken);
}
