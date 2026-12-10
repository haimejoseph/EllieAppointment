using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Tests.Appointments;

/// <summary>Erasing a customer's details from an appointment at their request.</summary>
public sealed class CustomerErasureTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _start = new(2026, 12, 8, 1, 0, 0, TimeSpan.Zero);
    private static readonly ContactDetails _contact = new("Juan dela Cruz", "juan@example.com", "0917 123 4567", "Allergic to latex");

    private readonly Service _haircut = new("Haircut", 45, _now);
    private readonly Guid _branchId = Guid.CreateVersion7();
    private readonly Guid _staffId = Guid.CreateVersion7();

    [Fact]
    public void A_past_appointment_keeps_its_time_and_service_but_loses_every_personal_detail()
    {
        var appointment = Book();
        appointment.LinkCustomer(new Customer("Juan dela Cruz", "juan@example.com", "0917 123 4567", _now));
        var later = _start.AddDays(3);
        appointment.MarkCompleted(later);

        appointment.EraseCustomer(later).Succeeded.Should().BeTrue();

        appointment.CustomerId.Should().BeNull();
        appointment.CustomerName.Should().Be(Appointment.ErasedCustomerName);
        appointment.CustomerEmail.Should().BeEmpty();
        appointment.CustomerMobile.Should().BeEmpty();
        appointment.Notes.Should().BeNull();
        appointment.ManageTokenHash.Should().BeNull();
        appointment.ReminderTokenHash.Should().BeNull();
        appointment.ManageTokenExpiresUtc.Should().BeNull();
        appointment.CustomerErasedUtc.Should().Be(later);
        appointment.Status.Should().Be(AppointmentStatus.Completed);
        appointment.StartUtc.Should().Be(_start);
        appointment.Services.Should().ContainSingle().Which.ServiceName.Should().Be("Haircut");
    }

    [Fact]
    public void An_upcoming_appointment_must_be_cancelled_first()
    {
        var appointment = Book();

        appointment.EraseCustomer(_now).Error.Should().Contain("Cancel it first");
        appointment.CustomerName.Should().Be("Juan dela Cruz");

        appointment.Cancel(CancelledBy.Business, _now);
        appointment.EraseCustomer(_now).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void A_request_still_waiting_for_its_code_must_run_out_first()
    {
        var hold = Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact, "123456", TimeSpan.FromMinutes(10), _now);

        hold.EraseCustomer(_now).Succeeded.Should().BeFalse();
        hold.EraseCustomer(_now.AddMinutes(11)).Succeeded.Should().BeTrue();
        hold.CodeHash.Should().BeNull();
    }

    [Fact]
    public void An_erased_request_gets_no_notice_and_leaves_the_follow_up_list()
    {
        var hold = Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact, "123456", TimeSpan.FromMinutes(10), _now);
        var later = _now.AddMinutes(11);
        hold.RecordFollowUp(new FollowUp(true, FollowUpOutcome.NoReply, "Called twice", later), later);
        hold.NeedsExpiryNotice(later).Should().BeTrue();
        hold.NeedsFollowUp(later).Should().BeTrue();

        hold.EraseCustomer(later);

        hold.NeedsExpiryNotice(later).Should().BeFalse();
        hold.NeedsFollowUp(later).Should().BeFalse();
        hold.FollowUp.Should().Be(FollowUp.None);
    }

    [Fact]
    public void Erasing_twice_keeps_the_first_time()
    {
        var appointment = Book();
        appointment.Cancel(CancelledBy.Customer, _now);
        appointment.EraseCustomer(_now);

        appointment.EraseCustomer(_now.AddDays(1)).Succeeded.Should().BeTrue();

        appointment.CustomerErasedUtc.Should().Be(_now);
    }

    private Appointment Book() => Appointment.Book(_branchId, _staffId, _haircut, _start, _contact, "manage-token", _now);
}
