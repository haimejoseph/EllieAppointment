using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Tests.Appointments;

/// <summary>When a customer gets a reminder, and when they hear that a request ran out without its code.</summary>
public sealed class AppointmentNoticeTests
{
    private static readonly TimeSpan _lead = TimeSpan.FromHours(24);
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _start = new(2026, 12, 10, 1, 0, 0, TimeSpan.Zero);
    private static readonly ContactDetails _contact = new("Juan dela Cruz", "juan@example.com", "0917 123 4567", null);

    private readonly Service _haircut = new("Haircut", 45, _now);
    private readonly Guid _branchId = Guid.CreateVersion7();
    private readonly Guid _staffId = Guid.CreateVersion7();

    [Fact]
    public void A_reminder_is_due_from_the_lead_time_until_the_start_once()
    {
        var appointment = Book(_now);

        appointment.NeedsReminder(_lead, _start - _lead - TimeSpan.FromMinutes(1)).Should().BeFalse("too early");
        appointment.NeedsReminder(_lead, _start - _lead).Should().BeTrue();
        appointment.NeedsReminder(_lead, _start).Should().BeFalse("too late");

        appointment.Remind("reminder-token", _lead, _start.AddHours(-23)).Succeeded.Should().BeTrue();

        appointment.ReminderSentUtc.Should().Be(_start.AddHours(-23));
        appointment.ReminderTokenHash.Should().Be(Secrets.Hash("reminder-token"));
        appointment.ManageTokenHash.Should().Be(Secrets.Hash("manage-token"), "the confirmation's link keeps working");
        appointment.NeedsReminder(_lead, _start.AddHours(-22)).Should().BeFalse("one reminder per time");
        appointment.Remind("again", _lead, _start.AddHours(-22)).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void An_appointment_confirmed_inside_the_lead_time_gets_no_reminder()
    {
        var appointment = Book(_start.AddHours(-5));

        appointment.NeedsReminder(_lead, _start.AddHours(-4)).Should().BeFalse("the confirmation just told them");
    }

    [Fact]
    public void A_moved_appointment_gets_a_reminder_for_its_new_time_unless_moved_inside_the_lead_time()
    {
        var appointment = Book(_now);
        appointment.Remind("reminder-token", _lead, _start.AddHours(-20));

        appointment.MoveTo(_staffId, _start.AddDays(3), _start.AddHours(-19));

        appointment.ReminderSentUtc.Should().BeNull();
        appointment.NeedsReminder(_lead, _start.AddDays(2)).Should().BeTrue();

        appointment.MoveTo(_staffId, _start.AddDays(2).AddHours(5), _start.AddDays(2));
        appointment.NeedsReminder(_lead, _start.AddDays(2).AddHours(1)).Should().BeFalse("the change email just told them");
    }

    [Theory]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.Completed)]
    public void Only_confirmed_appointments_get_reminders(AppointmentStatus status)
    {
        var appointment = Book(_now);
        if (status == AppointmentStatus.Cancelled)
        {
            appointment.Cancel(CancelledBy.Business, _now);
        }
        else
        {
            appointment.MarkCompleted(_start.AddMinutes(1));
        }

        appointment.NeedsReminder(_lead, _start.AddHours(-1)).Should().BeFalse();
    }

    [Fact]
    public void A_reminder_without_a_token_records_no_link()
    {
        var appointment = Book(_now);

        appointment.Remind(null, _lead, _start.AddHours(-23)).Succeeded.Should().BeTrue();

        appointment.ReminderTokenHash.Should().BeNull();
        appointment.ReminderSentUtc.Should().NotBeNull();
    }

    [Fact]
    public void A_request_whose_hold_ran_out_gets_one_notice_and_is_expired()
    {
        var hold = Hold();
        var expired = _now.AddMinutes(10);

        hold.NeedsExpiryNotice(expired.AddSeconds(-1)).Should().BeFalse("the hold still runs");
        hold.NeedsExpiryNotice(expired).Should().BeTrue();

        hold.RecordExpiryNotice(expired).Succeeded.Should().BeTrue();

        hold.Status.Should().Be(AppointmentStatus.Expired);
        hold.ExpiryNoticeSentUtc.Should().Be(expired);
        hold.NeedsExpiryNotice(expired.AddMinutes(5)).Should().BeFalse("once");
    }

    [Fact]
    public void No_notice_after_too_many_wrong_codes_or_once_the_time_has_passed()
    {
        var guessed = Hold();
        for (var attempt = 0; attempt < Appointment.MaxCodeAttempts; attempt++)
        {
            guessed.EnterCode("000000", Customer(), "token", _now.AddMinutes(1));
        }

        guessed.Status.Should().Be(AppointmentStatus.Expired);
        guessed.NeedsExpiryNotice(_now.AddMinutes(11)).Should().BeFalse("the page already said so");
        Hold().NeedsExpiryNotice(_start).Should().BeFalse("the time asked for has passed");
    }

    [Fact]
    public void A_confirmed_request_gets_no_notice()
    {
        var hold = Hold();
        hold.EnterCode("123456", Customer(), "token", _now.AddMinutes(1));

        hold.NeedsExpiryNotice(_now.AddMinutes(11)).Should().BeFalse();
    }

    private Appointment Book(DateTimeOffset at) => Appointment.Book(_branchId, _staffId, _haircut, _start, _contact, "manage-token", at);

    private Appointment Hold() => Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact, "123456", TimeSpan.FromMinutes(10), _now);

    private static Customer Customer() => new("Juan dela Cruz", "juan@example.com", "0917 123 4567", _now);
}
