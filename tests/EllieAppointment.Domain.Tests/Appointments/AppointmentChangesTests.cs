using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Tests.Appointments;

/// <summary>
/// What happens to an appointment after it is made: the business's own appointments, cancelling, moving, marking it
/// completed or missed, the customer's cutoff, and the follow-up list.
/// </summary>
public sealed class AppointmentChangesTests
{
    private const string Token = "manage-token";

    private static readonly DateTimeOffset _now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _start = new(2026, 12, 8, 1, 0, 0, TimeSpan.Zero);
    private static readonly ContactDetails _contact = new("Juan dela Cruz", "juan@example.com", "0917 123 4567", null);

    private readonly Service _haircut = Haircut();
    private readonly Guid _branchId = Guid.CreateVersion7();
    private readonly Guid _staffId = Guid.CreateVersion7();

    [Fact]
    public void A_booked_appointment_is_confirmed_at_once_with_a_private_link()
    {
        var appointment = Book();

        appointment.Status.Should().Be(AppointmentStatus.Confirmed);
        appointment.ConfirmedUtc.Should().Be(_now);
        appointment.CodeHash.Should().BeNull();
        appointment.HoldExpiresUtc.Should().BeNull();
        appointment.ManageTokenHash.Should().Be(Secrets.Hash(Token));
        appointment.ManageTokenExpiresUtc.Should().Be(_start.AddMinutes(45) + Appointment.ManageLinkAfterEnd);
        appointment.BlockedStartUtc.Should().Be(_start.AddMinutes(-5));
        appointment.BlockedEndUtc.Should().Be(_start.AddMinutes(60));
        appointment.Services.Should().ContainSingle().Which.ServiceName.Should().Be("Haircut");
    }

    [Fact]
    public void A_booked_appointment_links_the_customer_with_its_email()
    {
        var appointment = Book();
        var customer = new Customer("Old Name", "JUAN@example.com", "0918 000 0000", _now.AddDays(-30));

        appointment.LinkCustomer(customer);

        appointment.CustomerId.Should().Be(customer.Id);
        customer.Name.Should().Be("Juan dela Cruz");
        customer.Mobile.Should().Be("0917 123 4567");
        var other = () => Book().LinkCustomer(new Customer("Maria", "maria@example.com", "0917 123 4567", _now));
        other.Should().Throw<ArgumentException>();
        var twice = () => appointment.LinkCustomer(customer);
        twice.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_booked_appointment_needs_an_email_and_a_mobile()
    {
        var noEmail = () => Appointment.Book(_branchId, _staffId, _haircut, _start, _contact with { Email = "" }, Token, _now);
        var noMobile = () => Appointment.Book(_branchId, _staffId, _haircut, _start, _contact with { Mobile = "" }, Token, _now);

        noEmail.Should().Throw<ArgumentException>();
        noMobile.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Cancelling_frees_the_time_and_records_who_cancelled()
    {
        var appointment = Book();

        appointment.Cancel(CancelledBy.Business, _now.AddMinutes(5)).Succeeded.Should().BeTrue();

        appointment.Status.Should().Be(AppointmentStatus.Cancelled);
        appointment.CancelledBy.Should().Be(CancelledBy.Business);
        appointment.StatusChangedUtc.Should().Be(_now.AddMinutes(5));
        appointment.HoldsTime(_now.AddMinutes(5)).Should().BeFalse();
        appointment.Cancel(CancelledBy.Business, _now).Error.Should().Contain("Only a confirmed appointment");
    }

    [Fact]
    public void Only_confirmed_appointments_can_be_cancelled_or_moved()
    {
        var hold = Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact, "123456", TimeSpan.FromMinutes(10), _now);

        hold.Cancel(CancelledBy.Business, _now).Succeeded.Should().BeFalse();
        hold.MoveTo(_staffId, _start.AddHours(1), _now).Succeeded.Should().BeFalse();
        hold.Status.Should().Be(AppointmentStatus.Unverified);
    }

    [Fact]
    public void Moving_keeps_the_booked_length_and_buffers_and_extends_the_private_link()
    {
        var appointment = Book();
        var later = _start.AddHours(3);
        var otherStaff = Guid.CreateVersion7();

        // A change to the service afterwards does not change booked appointments.
        _haircut.SetDuration(90);
        appointment.MoveTo(otherStaff, later, _now).Succeeded.Should().BeTrue();

        appointment.StaffId.Should().Be(otherStaff);
        appointment.StartUtc.Should().Be(later);
        appointment.EndUtc.Should().Be(later.AddMinutes(45));
        appointment.BlockedStartUtc.Should().Be(later.AddMinutes(-5));
        appointment.BlockedEndUtc.Should().Be(later.AddMinutes(60));
        appointment.ManageTokenExpiresUtc.Should().Be(later.AddMinutes(45) + Appointment.ManageLinkAfterEnd);
        appointment.Status.Should().Be(AppointmentStatus.Confirmed);
    }

    [Fact]
    public void Moving_to_the_same_time_and_person_is_refused()
    {
        var appointment = Book();

        appointment.MoveTo(_staffId, _start, _now).Error.Should().Contain("already has");
        appointment.MoveTo(Guid.CreateVersion7(), _start, _now).Succeeded.Should().BeTrue("reassigning keeps the time");
    }

    [Fact]
    public void Attendance_is_marked_once_the_appointment_has_started_and_can_be_corrected()
    {
        var appointment = Book();

        appointment.MarkCompleted(_start.AddMinutes(-1)).Error.Should().Contain("once it has started");
        appointment.MarkCompleted(_start).Succeeded.Should().BeTrue();
        appointment.Status.Should().Be(AppointmentStatus.Completed);
        appointment.MarkNoShow(_start.AddDays(1)).Succeeded.Should().BeTrue();
        appointment.Status.Should().Be(AppointmentStatus.NoShow);
        appointment.MarkCompleted(_start.AddDays(1)).Succeeded.Should().BeTrue();
        appointment.Status.Should().Be(AppointmentStatus.Completed);
        appointment.Cancel(CancelledBy.Business, _start.AddDays(1)).Succeeded.Should().BeFalse("a completed appointment is history");
    }

    [Fact]
    public void Cancelled_appointments_cannot_be_marked()
    {
        var appointment = Book();
        appointment.Cancel(CancelledBy.Business, _now);

        appointment.MarkNoShow(_start.AddHours(1)).Succeeded.Should().BeFalse();
        appointment.Status.Should().Be(AppointmentStatus.Cancelled);
    }

    [Fact]
    public void Customers_can_cancel_until_the_cutoff()
    {
        var deadline = _start.AddHours(-24);

        Book().CustomerCanChange(24, deadline).Should().BeTrue();
        Book().CustomerCanChange(24, deadline.AddSeconds(1)).Should().BeFalse();

        var late = Book();
        late.CancelByCustomer(24, deadline.AddMinutes(1)).Error.Should().Be("Appointments can be changed online until 24 hours before they start. Please contact us instead.");
        late.Status.Should().Be(AppointmentStatus.Confirmed);

        var early = Book();
        early.CancelByCustomer(24, deadline).Succeeded.Should().BeTrue();
        early.CancelledBy.Should().Be(CancelledBy.Customer);
        early.CancelByCustomer(24, deadline).Error.Should().Be("This appointment can no longer be changed.");
    }

    [Fact]
    public void Customers_can_move_their_appointment_until_the_cutoff_keeping_the_staff_member()
    {
        var appointment = Book();

        appointment.MoveByCustomer(_start.AddDays(1), 1, _start.AddMinutes(-30)).Error.Should().Contain("1 hour before");
        appointment.MoveByCustomer(_now.AddMinutes(-1), 1, _now).Error.Should().Contain("future");
        appointment.MoveByCustomer(_start.AddDays(1), 1, _now).Succeeded.Should().BeTrue();

        appointment.StartUtc.Should().Be(_start.AddDays(1));
        appointment.StaffId.Should().Be(_staffId);
    }

    [Fact]
    public void Requests_that_did_not_become_appointments_and_cancelled_or_missed_ones_need_follow_up()
    {
        var hold = Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact, "123456", TimeSpan.FromMinutes(10), _now);
        hold.NeedsFollowUp(_now.AddMinutes(5)).Should().BeFalse("the customer may still enter the code");
        hold.NeedsFollowUp(_now.AddMinutes(10)).Should().BeTrue();

        var confirmed = Book();
        confirmed.NeedsFollowUp(_now).Should().BeFalse();
        confirmed.MarkNoShow(_start);
        confirmed.NeedsFollowUp(_start).Should().BeTrue();

        var completed = Book();
        completed.MarkCompleted(_start);
        completed.NeedsFollowUp(_start).Should().BeFalse();
    }

    [Fact]
    public void A_follow_up_note_is_recorded_only_for_appointments_on_the_list()
    {
        var note = FollowUp.Create(true, FollowUpOutcome.Booked, "  Called, booked again  ", _now).Value!;
        var appointment = Book();

        appointment.RecordFollowUp(note, _now).Error.Should().Contain("not on the follow-up list");
        appointment.Cancel(CancelledBy.Customer, _now);
        appointment.RecordFollowUp(note, _now).Succeeded.Should().BeTrue();

        appointment.FollowUp.Should().Be(new FollowUp(true, FollowUpOutcome.Booked, "Called, booked again", _now));
    }

    [Fact]
    public void A_follow_up_note_has_a_known_outcome_and_short_notes()
    {
        FollowUp.Create(false, (FollowUpOutcome)42, null, _now).Succeeded.Should().BeFalse();
        FollowUp.Create(false, FollowUpOutcome.None, new string('x', FollowUp.MaxNotesLength + 1), _now).Succeeded.Should().BeFalse();
        FollowUp.Create(false, FollowUpOutcome.None, "   ", _now).Value!.Notes.Should().BeNull();
    }

    private Appointment Book() => Appointment.Book(_branchId, _staffId, _haircut, _start, _contact, Token, _now);

    private static Service Haircut()
    {
        var service = new Service("Haircut", 45, _now);
        service.SetBuffers(5, 15);
        return service;
    }
}
