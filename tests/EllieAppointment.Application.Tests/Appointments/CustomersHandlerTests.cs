using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Tests.Availability;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>Customers and their history over in-memory stores, limited to the branches the admin may see.</summary>
public sealed class CustomersHandlerTests : IAsyncLifetime
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tuesday = ScheduleTestSetup.Today.AddDays(1);

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(13, 17), _cancellationToken);
        await BookAsync(_setup.Makati.Id, _setup.Ana.Id, 10, "juan@example.com");
        await BookAsync(_setup.Cebu.Id, _setup.Ben.Id, 14, "juan@example.com");
        await BookAsync(_setup.Cebu.Id, _setup.Ben.Id, 15, "maria@example.com", "Maria Santos");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_owner_sees_every_customer_with_their_whole_history()
    {
        var list = await _setup.CustomersHandler().ListAsync(null, _cancellationToken);

        list.Customers.Select(customer => customer.Email).Should().Equal("maria@example.com", "juan@example.com");
        list.Customers[1].Should().BeEquivalentTo(new { Name = "Juan dela Cruz", Appointments = 2, LastLocalStart = ScheduleTestSetup.Local(_tuesday, 14) });
        (await _setup.CustomersHandler().ListAsync("MARIA", _cancellationToken)).Customers.Should().ContainSingle();
        var history = (await _setup.CustomersHandler().HistoryAsync(list.Customers[1].Id, _cancellationToken))!;
        history.Appointments.Select(appointment => appointment.BranchName).Should().Equal(["Cebu", "Makati"], "latest first");
    }

    [Fact]
    public async Task A_branch_manager_sees_only_customers_and_appointments_of_their_branches()
    {
        var everyone = (await _setup.CustomersHandler().ListAsync(null, _cancellationToken)).Customers;
        _setup.SignInAsManager();

        var list = await _setup.CustomersHandler().ListAsync(null, _cancellationToken);

        list.Customers.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Email = "juan@example.com", Appointments = 1 });
        (await _setup.CustomersHandler().HistoryAsync(list.Customers[0].Id, _cancellationToken))!.Appointments
            .Should().ContainSingle().Which.BranchName.Should().Be("Makati");
        (await _setup.CustomersHandler().HistoryAsync(everyone.Single(customer => customer.Email == "maria@example.com").Id, _cancellationToken))
            .Should().BeNull("Maria has appointments only in Cebu");
    }

    private async Task BookAsync(Guid branchId, Guid staffId, int hour, string email, string name = "Juan dela Cruz")
    {
        var booked = await _setup.AppointmentsHandler().BookAsync(
            new NewAppointmentInput(branchId, _setup.Haircut.Id, staffId, ScheduleTestSetup.Local(_tuesday, hour), name, email, "0917 123 4567", null),
            _cancellationToken);
        booked.Succeeded.Should().BeTrue(booked.Error);
    }
}
