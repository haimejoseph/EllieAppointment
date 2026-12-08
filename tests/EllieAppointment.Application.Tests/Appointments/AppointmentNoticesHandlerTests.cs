using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>
/// Reminders and "request not completed" notices over in-memory stores. Makati (Ayala Avenue, Makati City) is open
/// 09:00-17:00 on weekdays. Now is Monday 7 December 2026, 10:00 in Manila; Juan has a haircut with Ana on
/// Wednesday 9 December at 10:00, booked now.
/// </summary>
public sealed class AppointmentNoticesHandlerTests : IAsyncLifetime
{
    private static readonly TimeZoneInfo _manila = LocalTimes.Zone("Asia/Manila");
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _wednesday = ScheduleTestSetup.Today.AddDays(2);
    private Guid _appointmentId;

    public async ValueTask InitializeAsync()
    {
        _setup.Makati.SetAddress("6750 Ayala Avenue", "Makati City", null, null);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        _appointmentId = (await _setup.AppointmentsHandler().BookAsync(
            new NewAppointmentInput(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, ScheduleTestSetup.Local(_wednesday, 10), "Juan dela Cruz", "juan@example.com", "0917 123 4567", null),
            _cancellationToken)).Value;
        _setup.Emails.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_reminder_goes_out_a_day_before_once_with_the_branch_and_a_working_link()
    {
        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(-1), 9, 55);
        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).Should().Be(new NoticesSent(0, 0), "not yet 24 hours before");

        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(-1), 10, 5);
        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).Should().Be(new NoticesSent(1, 0));

        var reminder = _setup.Emails.QueuedTo("juan@example.com").Should().ContainSingle().Subject;
        reminder.Kind.Should().Be(EmailKind.Reminder);
        reminder.SendBefore.Should().Be(Utc(_wednesday, 10), "a reminder after the start is no use");
        reminder.Message.Subject.Should().Be("Reminder: Haircut on Wednesday, 9 December 2026 at 10:00 AM");
        reminder.Message.SenderName.Should().Be("Bella Salon");
        reminder.Message.TextBody.Should().Contain("At Makati, 6750 Ayala Avenue, Makati City").And.Contain("With Ana");

        var token = reminder.Message.TextBody.Split("https://bella.example/my-appointment/")[1].Split('\n')[0].Trim();
        var found = await _setup.ManageHandler().FindAsync(token, _cancellationToken);
        found!.Appointment.Id.Should().Be(_appointmentId, "the reminder's link opens the same page as the confirmation's");

        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(-1), 10, 10);
        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).Should().Be(new NoticesSent(0, 0), "one reminder per appointment");
    }

    [Fact]
    public async Task A_suspended_business_still_reminds_but_without_a_link_and_a_cancelled_one_does_not()
    {
        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(-1), 10, 5);

        (await Handler().SendDueAsync(ClientStatus.Cancelled, _cancellationToken)).Should().Be(new NoticesSent(0, 0));
        _setup.Emails.Sent.Should().BeEmpty();

        (await Handler().SendDueAsync(ClientStatus.Suspended, _cancellationToken)).Should().Be(new NoticesSent(1, 0));
        var reminder = _setup.Emails.To("juan@example.com").Single();
        reminder.TextBody.Should().NotContain("http").And.Contain("If you cannot come");
        _setup.Appointments.Appointments.Single(appointment => appointment.Id == _appointmentId).ReminderTokenHash.Should().BeNull();
    }

    [Fact]
    public async Task A_moved_appointment_is_reminded_of_its_new_time()
    {
        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(-1), 10, 5);
        await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken);
        (await _setup.AppointmentsHandler().MoveAsync(_appointmentId, _setup.Ana.Id, ScheduleTestSetup.Local(_wednesday.AddDays(2), 11), _cancellationToken)).Succeeded.Should().BeTrue();
        _setup.Emails.Clear();

        _setup.Clock.UtcNow = Utc(_wednesday.AddDays(1), 11, 30);
        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).Reminders.Should().Be(1);
        _setup.Emails.To("juan@example.com").Single().Subject.Should().Be("Reminder: Haircut on Friday, 11 December 2026 at 11:00 AM");
    }

    [Fact]
    public async Task A_request_whose_code_was_not_entered_gets_one_notice_with_a_link_to_choose_again()
    {
        await HoldAsync("maria@example.com");
        _setup.Emails.Clear();

        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(9);
        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).ExpiryNotices.Should().Be(0, "the hold still runs");

        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(11);
        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).Should().Be(new NoticesSent(0, 1));

        var notice = _setup.Emails.QueuedTo("maria@example.com").Should().ContainSingle().Subject;
        notice.Kind.Should().Be(EmailKind.RequestExpired);
        notice.Message.Subject.Should().Be("Not completed: your request for Haircut");
        notice.Message.TextBody.Should().Contain("the time is free again and nothing is booked")
            .And.Contain($"https://bella.example/appointment/makati/{_setup.Haircut.Id}");
        _setup.Appointments.Appointments.Single(appointment => appointment.CustomerEmail == "maria@example.com").Status.Should().Be(AppointmentStatus.Expired);

        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).ExpiryNotices.Should().Be(0, "once");
    }

    [Fact]
    public async Task Someone_who_tried_again_hears_only_about_their_latest_request_and_a_suspended_business_sends_none()
    {
        await HoldAsync("maria@example.com", hour: 14);
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(2);
        var second = await HoldAsync("MARIA@example.com", hour: 15);
        _setup.Emails.Clear();

        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddMinutes(20);
        (await Handler().SendDueAsync(ClientStatus.Suspended, _cancellationToken)).ExpiryNotices.Should().Be(0, "a suspended site cannot take a new request");
        (await Handler().SendDueAsync(ClientStatus.Active, _cancellationToken)).ExpiryNotices.Should().Be(1);

        _setup.Emails.Sent.Single().TextBody.Should().Contain("3:00 PM");
        _setup.Appointments.Appointments.Single(appointment => appointment.Id == second).ExpiryNoticeSentUtc.Should().NotBeNull();
    }

    private AppointmentNoticesHandler Handler() => _setup.NoticesHandler();

    private async Task<Guid> HoldAsync(string email, int hour = 14)
    {
        var handler = new AppointmentRequestHandler(_setup.Slots(), _setup.Appointments, _setup.Catalog, _setup.Alerts, _setup.Emails, new AppointmentSettings(), _setup.Clock);
        var request = new AppointmentRequest(_setup.Makati.Id, _setup.Haircut.Id, _setup.Ana.Id, Utc(_wednesday, hour), "Maria Santos", email, "0917 123 4567", null, AcceptedPrivacyNotice: true, Honeypot: null);
        var held = await handler.HoldAsync(request, _cancellationToken);
        held.Succeeded.Should().BeTrue(held.Error);
        return held.Value!.AppointmentId;
    }

    private static DateTimeOffset Utc(DateOnly date, int hour, int minute = 0) => LocalTimes.ToUtc(_manila, date, hour * 60 + minute);
}
