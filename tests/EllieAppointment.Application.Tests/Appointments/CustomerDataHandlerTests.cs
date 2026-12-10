using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>A customer's Data Privacy Act requests: a copy of their data, and erasure.</summary>
public sealed class CustomerDataHandlerTests : IAsyncLifetime
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tuesday = ScheduleTestSetup.Today.AddDays(1);

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(13, 17), _cancellationToken);
        await BookAsync(_setup.Makati.Id, _setup.Ana.Id, 10, "juan@example.com", "Juan dela Cruz", "Allergic to latex");
        await BookAsync(_setup.Cebu.Id, _setup.Ben.Id, 14, "JUAN@example.com", "Juan D. Cruz", null);
        await BookAsync(_setup.Cebu.Id, _setup.Ben.Id, 15, "maria@example.com", "Maria Santos", null);
        _setup.Appointments.Inquiries.Add(Inquiry.ForMessage(_setup.Makati.Id, "Juan", "Juan@Example.com", null, "Do you do color?", ScheduleTestSetup.Now));
        _setup.Appointments.Inquiries.Add(Inquiry.ForMessage(_setup.Makati.Id, "Maria", "maria@example.com", null, "Open on Sunday?", ScheduleTestSetup.Now));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Customer Juan => _setup.Appointments.Customers.Single(customer => customer.NormalizedEmail == "juan@example.com");

    [Fact]
    public async Task The_owner_gets_everything_held_about_the_customer_on_the_business_clock()
    {
        var export = (await _setup.CustomerDataHandler().ExportAsync(Juan.Id, _cancellationToken)).Value!;

        export.Customer.Should().BeEquivalentTo(new { Email = "juan@example.com", Mobile = "0917 123 4567" });
        export.Appointments.Select(row => (row.Branch, row.Start, row.Service, row.Staff)).Should().Equal(
            ("Makati", ScheduleTestSetup.Local(_tuesday, 10), "Haircut", "Ana"),
            ("Cebu", ScheduleTestSetup.Local(_tuesday, 14), "Haircut", "Ben"));
        export.Appointments[0].Notes.Should().Be("Allergic to latex");
        export.Inquiries.Should().ContainSingle().Which.Message.Should().Be("Do you do color?");
        _setup.Audit.Entries.Where(entry => entry.Action.StartsWith("customer.")).Should().ContainSingle().Which.Should().Be(
            (_setup.ClientId, AuditActions.CustomerDataExported, "Customer data downloaded: 2 appointments, 1 inquiry.", (Guid?)Juan.Id));
    }

    [Fact]
    public async Task Only_the_owner_may_download_or_erase()
    {
        var juan = Juan.Id;
        _setup.SignInAsManager();

        (await _setup.CustomerDataHandler().ExportAsync(juan, _cancellationToken)).Error.Should().Contain("Only the business owner");
        (await _setup.CustomerDataHandler().EraseAsync(juan, _cancellationToken)).Error.Should().Contain("Only the business owner");
        _setup.Audit.Entries.Should().NotContain(entry => entry.Action.StartsWith("customer."));
    }

    [Fact]
    public async Task Upcoming_appointments_must_be_cancelled_first_and_nothing_changes_until_then()
    {
        var juan = Juan.Id;

        var refused = await _setup.CustomerDataHandler().EraseAsync(juan, _cancellationToken);

        refused.Error.Should().Contain("Cancel it first");
        _setup.Appointments.Appointments.Should().NotContain(appointment => appointment.CustomerErasedUtc != null);
        _setup.Appointments.Customers.Should().Contain(customer => customer.Id == juan);
    }

    [Fact]
    public async Task Erasing_keeps_the_appointments_without_details_and_deletes_the_rest()
    {
        var juan = Juan.Id;
        _setup.Clock.UtcNow = ScheduleTestSetup.Now.AddDays(3);

        (await _setup.CustomerDataHandler().EraseAsync(juan, _cancellationToken)).Succeeded.Should().BeTrue();

        _setup.Appointments.Appointments.Where(appointment => appointment.CustomerErasedUtc != null)
            .Should().HaveCount(2).And.OnlyContain(appointment => appointment.CustomerName == Appointment.ErasedCustomerName && appointment.CustomerEmail == "" && appointment.Notes == null);
        _setup.Appointments.Appointments.Should().ContainSingle(appointment => appointment.CustomerName == "Maria Santos");
        _setup.Appointments.Customers.Select(customer => customer.Email).Should().Equal("maria@example.com");
        _setup.Appointments.Inquiries.Select(inquiry => inquiry.Name).Should().Equal("Maria");
        _setup.Audit.Entries.Where(entry => entry.Action == AuditActions.CustomerErased).Should().ContainSingle().Which.Summary.Should().Be("Customer details erased: 2 appointments kept without them, 1 inquiry deleted.")
            .And.NotContain("Juan").And.NotContain("juan@");
        (await _setup.CustomerDataHandler().ExportAsync(juan, _cancellationToken)).Error.Should().Be(CustomerDataHandler.NotFound);
    }

    private async Task BookAsync(Guid branchId, Guid staffId, int hour, string email, string name, string? notes)
    {
        var booked = await _setup.AppointmentsHandler().BookAsync(
            new NewAppointmentInput(branchId, _setup.Haircut.Id, staffId, ScheduleTestSetup.Local(_tuesday, hour), name, email, "0917 123 4567", notes),
            _cancellationToken);
        booked.Succeeded.Should().BeTrue(booked.Error);
    }
}
