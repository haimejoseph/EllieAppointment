using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Tests.Appointments;

public sealed class AppointmentTests
{
    private const string Code = "123456";
    private const string Token = "manage-token";

    private static readonly DateTimeOffset _now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _start = new(2026, 12, 8, 1, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _holdFor = TimeSpan.FromMinutes(10);
    private static readonly ContactDetails _contact = new("Juan dela Cruz", "Juan@Example.com", "+63 917 123 4567", "  First visit  ");

    private readonly Service _haircut = HaircutWithBuffers();
    private readonly Guid _branchId = Guid.CreateVersion7();
    private readonly Guid _staffId = Guid.CreateVersion7();

    [Fact]
    public void A_hold_takes_the_staff_members_time_including_the_buffers()
    {
        var appointment = Hold();

        appointment.Status.Should().Be(AppointmentStatus.Unverified);
        appointment.StartUtc.Should().Be(_start);
        appointment.EndUtc.Should().Be(_start.AddMinutes(45));
        appointment.BlockedStartUtc.Should().Be(_start.AddMinutes(-5));
        appointment.BlockedEndUtc.Should().Be(_start.AddMinutes(45 + 15));
        appointment.HoldExpiresUtc.Should().Be(_now + _holdFor);
        appointment.CustomerId.Should().BeNull("the email is not proven yet");
        appointment.Notes.Should().Be("First visit");
        appointment.CodesSent.Should().Be(1);
    }

    [Fact]
    public void A_hold_keeps_the_services_details_as_they_were()
    {
        var appointment = Hold();

        var line = appointment.Services.Should().ContainSingle().Subject;
        line.AppointmentId.Should().Be(appointment.Id);
        line.ServiceId.Should().Be(_haircut.Id);
        line.ServiceName.Should().Be("Haircut");
        line.DurationMinutes.Should().Be(45);
        line.Price.Should().Be(350m);
        line.BufferBeforeMinutes.Should().Be(5);
        line.BufferAfterMinutes.Should().Be(15);
    }

    [Fact]
    public void The_code_is_stored_only_as_a_hash()
    {
        var appointment = Hold();

        appointment.CodeHash.Should().NotBeNullOrEmpty().And.NotContain(Code);
        appointment.CodeHash.Should().Be(Secrets.HashCode(appointment.Id, Code));
    }

    [Fact]
    public void A_hold_cannot_start_in_the_past_or_carry_invalid_details()
    {
        var past = () => Appointment.Hold(_branchId, _staffId, _haircut, _now, _contact, Code, _holdFor, _now);
        var noMobile = () => Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact with { Mobile = "12" }, Code, _holdFor, _now);
        var longNotes = () => Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact with { Notes = new string('x', 1001) }, Code, _holdFor, _now);
        var shortCode = () => Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact, "1234", _holdFor, _now);

        past.Should().Throw<ArgumentException>();
        noMobile.Should().Throw<ArgumentException>();
        longNotes.Should().Throw<ArgumentException>();
        shortCode.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void An_unverified_hold_keeps_the_time_only_until_it_expires()
    {
        var appointment = Hold();

        appointment.HoldsTime(_now.AddMinutes(9)).Should().BeTrue();
        appointment.HoldsTime(_now + _holdFor).Should().BeFalse();
    }

    [Fact]
    public void The_right_code_confirms_the_appointment_for_the_customer()
    {
        var appointment = Hold();
        var customer = NewCustomer();

        var outcome = appointment.EnterCode(" 123456 ", customer, Token, _now.AddMinutes(3));

        outcome.Should().Be(CodeOutcome.Confirmed);
        appointment.Status.Should().Be(AppointmentStatus.Confirmed);
        appointment.CustomerId.Should().Be(customer.Id);
        appointment.ConfirmedUtc.Should().Be(_now.AddMinutes(3));
        appointment.CodeHash.Should().BeNull("a used code is never kept");
        appointment.ManageTokenHash.Should().Be(Secrets.Hash(Token));
        appointment.ManageTokenExpiresUtc.Should().Be(appointment.EndUtc.AddDays(7));
        appointment.HoldsTime(_start.AddDays(30)).Should().BeTrue("a confirmed appointment keeps its time");
    }

    [Fact]
    public void Confirming_updates_an_existing_customers_name_and_mobile()
    {
        var appointment = Hold();
        var customer = new Customer("Juan", "juan@example.com", "0917 000 0000", _now.AddDays(-30));

        appointment.EnterCode(Code, customer, Token, _now).Should().Be(CodeOutcome.Confirmed);

        customer.Name.Should().Be("Juan dela Cruz");
        customer.Mobile.Should().Be("+63 917 123 4567");
    }

    [Fact]
    public void The_customer_must_have_the_email_the_code_was_sent_to()
    {
        var appointment = Hold();
        var stranger = new Customer("Someone", "someone@example.com", "0917 000 0000", _now);

        var enter = () => appointment.EnterCode(Code, stranger, Token, _now);

        enter.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Wrong_codes_are_counted_and_the_last_allowed_one_releases_the_time()
    {
        var appointment = Hold();

        for (var attempt = 1; attempt < Appointment.MaxCodeAttempts; attempt++)
        {
            appointment.EnterCode("000000", NewCustomer(), Token, _now).Should().Be(CodeOutcome.WrongCode);
            appointment.CodeAttemptsLeft.Should().Be(Appointment.MaxCodeAttempts - attempt);
        }

        appointment.EnterCode("000000", NewCustomer(), Token, _now).Should().Be(CodeOutcome.TooManyAttempts);
        appointment.Status.Should().Be(AppointmentStatus.Expired);
        appointment.HoldsTime(_now).Should().BeFalse();
        appointment.EnterCode(Code, NewCustomer(), Token, _now).Should().Be(CodeOutcome.Expired, "the right code is too late now");
    }

    [Fact]
    public void A_code_entered_after_the_hold_ran_out_expires_the_request()
    {
        var appointment = Hold();

        var outcome = appointment.EnterCode(Code, NewCustomer(), Token, _now + _holdFor);

        outcome.Should().Be(CodeOutcome.Expired);
        appointment.Status.Should().Be(AppointmentStatus.Expired);
        appointment.CustomerId.Should().BeNull();
    }

    [Fact]
    public void Entering_the_code_again_after_confirming_changes_nothing()
    {
        var appointment = Hold();
        appointment.EnterCode(Code, NewCustomer(), Token, _now);

        appointment.EnterCode(Code, NewCustomer(), "another-token", _now).Should().Be(CodeOutcome.AlreadyConfirmed);

        appointment.ManageTokenHash.Should().Be(Secrets.Hash(Token));
    }

    [Fact]
    public void A_new_code_replaces_the_old_one_and_resets_the_attempts()
    {
        var appointment = Hold();
        appointment.EnterCode("000000", NewCustomer(), Token, _now);

        appointment.ReplaceCode("654321", _now.AddMinutes(1)).Succeeded.Should().BeTrue();

        appointment.CodesSent.Should().Be(2);
        appointment.CodeAttemptsLeft.Should().Be(Appointment.MaxCodeAttempts);
        appointment.EnterCode(Code, NewCustomer(), Token, _now.AddMinutes(2)).Should().Be(CodeOutcome.WrongCode, "the old code no longer works");
        appointment.EnterCode("654321", NewCustomer(), Token, _now.AddMinutes(2)).Should().Be(CodeOutcome.Confirmed);
    }

    [Fact]
    public void New_codes_are_limited_in_number_and_spacing()
    {
        var appointment = Hold();

        appointment.ReplaceCode("111111", _now.AddSeconds(30)).Error.Should().Contain("wait a minute");
        appointment.ReplaceCode("111111", _now.AddMinutes(1)).Succeeded.Should().BeTrue();
        appointment.ReplaceCode("222222", _now.AddMinutes(2)).Succeeded.Should().BeTrue();
        appointment.ReplaceCode("333333", _now.AddMinutes(3)).Error.Should().Contain("cannot send more codes");
    }

    [Fact]
    public void No_new_code_is_sent_for_an_expired_request()
    {
        var appointment = Hold();

        appointment.ReplaceCode("111111", _now + _holdFor).Error.Should().Contain("expired");
    }

    [Fact]
    public void Each_appointment_hashes_the_same_code_differently()
    {
        var first = Hold();
        var second = Hold();

        first.CodeHash.Should().NotBe(second.CodeHash);
    }

    private Appointment Hold() => Appointment.Hold(_branchId, _staffId, _haircut, _start, _contact, Code, _holdFor, _now);

    private static Customer NewCustomer() => new("Juan dela Cruz", "juan@example.com", "+63 917 123 4567", _now);

    private static Service HaircutWithBuffers()
    {
        var service = new Service("Haircut", 45, _now);
        service.SetPrice(350m);
        service.SetBuffers(5, 15);
        return service;
    }
}
