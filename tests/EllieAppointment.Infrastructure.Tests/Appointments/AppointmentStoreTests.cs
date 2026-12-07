using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

public sealed class AppointmentStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Bookings_are_appointments_and_live_holds_of_the_asked_staff_with_their_buffers()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var bea = await DoubleBookingTests.AddStaffAsync(data, client.Id, saved.BranchId, "Bea");
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);
        service.SetBuffers(10, 5);
        var store = data.ForClient<IAppointmentStore>(client.Id);
        var start = AppointmentTestData.Start;
        var held = AppointmentTestData.NewHold(saved, service, start);
        var expired = AppointmentTestData.NewHold(saved, service, start.AddHours(2), now: DateTimeOffset.UtcNow.AddMinutes(-20));
        var beas = AppointmentTestData.NewHold(saved, service, start, staffId: bea);
        foreach (var hold in new[] { held, expired, beas })
        {
            (await store.AddHoldAsync(hold, _cancellationToken)).Should().Be(HoldOutcome.Held);
        }

        var bookings = await store.ListBookingsAsync([saved.StaffId], start.AddDays(-1), start.AddDays(1), _cancellationToken);

        var booking = bookings.Should().ContainSingle("the expired hold and Bea's appointment are left out").Subject;
        booking.StaffId.Should().Be(saved.StaffId);
        booking.StartUtc.Should().Be(start);
        booking.BlockedTime.Start.Should().Be(start.AddMinutes(-10));
        booking.BlockedTime.End.Should().Be(start.AddMinutes(45 + 5));
        (await store.ListBookingsAsync([saved.StaffId], start.AddHours(1), start.AddDays(1), _cancellationToken)).Should().BeEmpty();
        (await data.ForClient<IAppointmentStore>(Guid.CreateVersion7()).ListBookingsAsync([saved.StaffId], start.AddDays(-1), start.AddDays(1), _cancellationToken))
            .Should().BeEmpty("another client never sees them");
    }

    [Fact]
    public async Task The_right_code_confirms_and_creates_the_customer_once_per_email()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);

        var (first, token) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var secondHold = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(3), AppointmentTestData.Juan with { Email = "JUAN@example.com", Mobile = "0918 765 4321" });
        var outcome = await data.ForClient<IAppointmentStore>(client.Id).EnterCodeAsync(
            secondHold.Id, (appointment, customer) => appointment.EnterCode(AppointmentTestData.Code, customer, Secrets.NewToken(), DateTimeOffset.UtcNow), _cancellationToken);

        outcome.Should().Be(CodeOutcome.Confirmed);
        var second = await data.ForClient<IAppointmentStore>(client.Id).FindAsync(secondHold.Id, _cancellationToken);
        second!.CustomerId.Should().Be(first.CustomerId);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        var customer = await context.Customers.SingleAsync(_cancellationToken);
        customer.Email.Should().Be("juan@example.com");
        customer.Mobile.Should().Be("0918 765 4321", "the newest mobile number is kept");
        (await data.ForClient<IAppointmentStore>(client.Id).FindByManageTokenHashAsync(Secrets.Hash(token), _cancellationToken))!.Id.Should().Be(first.Id);
    }

    [Fact]
    public async Task A_wrong_code_does_not_create_a_customer_and_parallel_guesses_respect_the_attempt_limit()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var hold = await AppointmentTestData.AddHoldAsync(data, client.Id, saved);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 12).Select(index =>
            data.ForClient<IAppointmentStore>(client.Id).EnterCodeAsync(
                hold.Id, (appointment, customer) => appointment.EnterCode($"{index:D6}", customer, Secrets.NewToken(), DateTimeOffset.UtcNow), _cancellationToken)));

        outcomes.Count(outcome => outcome == CodeOutcome.WrongCode).Should().Be(Appointment.MaxCodeAttempts - 1);
        outcomes.Count(outcome => outcome == CodeOutcome.TooManyAttempts).Should().Be(1);
        outcomes.Count(outcome => outcome == CodeOutcome.Expired).Should().Be(12 - Appointment.MaxCodeAttempts);
        var stored = await data.ForClient<IAppointmentStore>(client.Id).FindAsync(hold.Id, _cancellationToken);
        stored!.Status.Should().Be(AppointmentStatus.Expired);
        stored.CodeAttempts.Should().Be(Appointment.MaxCodeAttempts);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        (await context.Customers.AnyAsync(_cancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task Another_clients_appointment_is_never_found_or_changed()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var other = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var (appointment, token) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var hold = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(4));
        var otherStore = data.ForClient<IAppointmentStore>(other.Id);

        (await otherStore.FindAsync(appointment.Id, _cancellationToken)).Should().BeNull();
        (await otherStore.FindByManageTokenHashAsync(Secrets.Hash(token), _cancellationToken)).Should().BeNull();
        (await otherStore.EnterCodeAsync(hold.Id, (found, customer) => found.EnterCode(AppointmentTestData.Code, customer, "x", DateTimeOffset.UtcNow), _cancellationToken)).Should().BeNull();
        (await otherStore.UpdateAsync(hold.Id, found => found.ReplaceCode("654321", DateTimeOffset.UtcNow.AddMinutes(2)), _cancellationToken)).Error.Should().Contain("could not be found");
        (await data.ForClient<IAppointmentStore>(client.Id).FindAsync(hold.Id, _cancellationToken))!.Status.Should().Be(AppointmentStatus.Unverified);
    }

    [Fact]
    public async Task Requests_are_counted_by_email_whatever_its_letter_case()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var since = DateTimeOffset.UtcNow.AddMinutes(-1);
        await AppointmentTestData.AddHoldAsync(data, client.Id, saved);
        await AppointmentTestData.AddHoldAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(2), AppointmentTestData.Juan with { Email = "Juan@Example.com" });
        await AppointmentTestData.AddHoldAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(4), AppointmentTestData.Juan with { Email = "maria@example.com" });

        var store = data.ForClient<IAppointmentStore>(client.Id);

        (await store.CountRequestsAsync("JUAN@example.com", since, _cancellationToken)).Should().Be(2);
        (await store.CountRequestsAsync("juan@example.com", DateTimeOffset.UtcNow.AddMinutes(1), _cancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task Alerts_go_to_the_branchs_managers_or_else_the_owner()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var other = await data.CreateClientAsync(_cancellationToken);
        var owner = await data.CreateUserAsync(AccountKind.Owner, client.Id, _cancellationToken);
        var manager = await data.CreateUserAsync(AccountKind.BranchManager, client.Id, _cancellationToken);
        await data.CreateUserAsync(AccountKind.Owner, other.Id, _cancellationToken);
        var managed = (await data.ForClient<IBranchStore>(client.Id).ListAsync(_cancellationToken)).Single().Id;
        var unmanaged = await AddBranchAsync(data, client.Id, "Cebu");
        await data.ForClient<IBranchStore>(client.Id).SetManagerBranchesAsync(manager.Id, [managed], _cancellationToken);
        var recipients = data.ForClient<IAlertRecipients>(client.Id);

        (await recipients.ForBranchAsync(managed, _cancellationToken)).Should().Equal(manager.Email);
        (await recipients.ForBranchAsync(unmanaged, _cancellationToken)).Should().Equal(owner.Email);
        (await data.ForClient<IAlertRecipients>(other.Id).ForBranchAsync(managed, _cancellationToken)).Should().NotContain([manager.Email, owner.Email]);
    }

    [Fact]
    public async Task Staff_and_branches_with_upcoming_appointments_cannot_be_deactivated()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var cebu = await AddBranchAsync(data, client.Id, "Cebu");
        await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        await AppointmentTestData.AddHoldAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(3));
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            await system.Clients.Where(candidate => candidate.Id == client.Id).ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.BranchLimit, 2), _cancellationToken);
        }

        var deactivateStaff = await data.ForClient<ICatalogStore>(client.Id).UpdateAsync(catalog => catalog.DeactivateStaff(saved.StaffId), _cancellationToken);
        var moveStaff = await data.ForClient<ICatalogStore>(client.Id).UpdateAsync(catalog => catalog.MoveStaff(saved.StaffId, cebu), _cancellationToken);
        var deactivateBranch = await data.ForClient<IBranchStore>(client.Id).UpdateAsync(branches => branches.Deactivate(saved.BranchId), _cancellationToken);

        deactivateStaff.Error.Should().Be("Ana has 2 upcoming appointments. Reassign or cancel them before deactivating them.");
        moveStaff.Error.Should().Contain("Ana has 2 upcoming appointments");
        deactivateBranch.Error.Should().Contain("has 2 upcoming appointments");
        (await data.ForClient<IBranchStore>(client.Id).UpdateAsync(branches => branches.Deactivate(cebu), _cancellationToken)).Succeeded.Should().BeTrue();
    }

    private static async Task<Guid> AddBranchAsync(DataAccess data, Guid clientId, string name)
    {
        var branch = new Branch(name, name.ToLowerInvariant(), DataAccess.Now);
        branch.AssignToClient(clientId);
        await using var system = await data.SystemAsync(TestContext.Current.CancellationToken);
        system.Branches.Add(branch);
        await system.SaveChangesAsync(TestContext.Current.CancellationToken);
        return branch.Id;
    }
}
