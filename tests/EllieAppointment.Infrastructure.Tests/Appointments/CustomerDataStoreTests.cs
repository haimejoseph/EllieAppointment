using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>One customer's data on the real database: found by record and by email, erased in one transaction.</summary>
public sealed class CustomerDataStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_customers_data_is_their_appointments_and_inquiries_by_record_or_email_in_their_client_only()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var (client, saved, juan) = await ClientWithJuanAsync(data);
        var request = await AppointmentTestData.AddHoldAsync(data, client, saved, AppointmentTestData.Start.AddHours(3),
            AppointmentTestData.Juan with { Email = "JUAN@example.com" });
        await AppointmentTestData.AddHoldAsync(data, client, saved, AppointmentTestData.Start.AddHours(5), AppointmentTestData.Juan with { Email = "maria@example.com" });
        await AddMessageAsync(data, client, saved.BranchId, "Juan@Example.com");
        await AddMessageAsync(data, client, saved.BranchId, "maria@example.com");
        var other = await data.CreateClientAsync(_cancellationToken);
        var otherSaved = await CatalogIsolationTests.AddCatalogAsync(data, other.Id);
        await AppointmentTestData.AddConfirmedAsync(data, other.Id, otherSaved);

        var found = (await data.ForClient<ICustomerDataStore>(client).LoadAsync(juan.Customer, _cancellationToken))!;

        found.Customer.Email.Should().Be("juan@example.com");
        found.Appointments.Select(appointment => appointment.Id).Should().Equal(juan.Appointment, request.Id);
        found.Appointments.Should().OnlyContain(appointment => appointment.Services.Count == 1);
        found.Inquiries.Should().ContainSingle().Which.Email.Should().Be("Juan@Example.com");
        (await data.ForClient<ICustomerDataStore>(other.Id).LoadAsync(juan.Customer, _cancellationToken)).Should().BeNull("another client cannot see the customer");
    }

    [Fact]
    public async Task Erasing_saves_the_appointments_without_details_and_deletes_the_record_and_inquiries()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var (client, saved, juan) = await ClientWithJuanAsync(data);
        await AddMessageAsync(data, client, saved.BranchId, "juan@example.com");
        await AddMessageAsync(data, client, saved.BranchId, "maria@example.com");
        var other = await data.CreateClientAsync(_cancellationToken);
        var otherSaved = await CatalogIsolationTests.AddCatalogAsync(data, other.Id);
        var (otherJuan, _) = await AppointmentTestData.AddConfirmedAsync(data, other.Id, otherSaved);
        var later = AppointmentTestData.Start.AddDays(2);

        var outcome = await data.ForClient<ICustomerDataStore>(client).EraseAsync(juan.Customer, found =>
        {
            found.Appointments.ToList().ForEach(appointment => appointment.EraseCustomer(later));
            return Result.Success;
        }, _cancellationToken);

        outcome!.Succeeded.Should().BeTrue();
        await using var check = await data.SystemAsync(_cancellationToken);
        var erased = await check.Appointments.SingleAsync(appointment => appointment.Id == juan.Appointment, _cancellationToken);
        erased.Should().BeEquivalentTo(new { CustomerName = Appointment.ErasedCustomerName, CustomerEmail = "", CustomerMobile = "", CustomerId = (Guid?)null, ManageTokenHash = (string?)null });
        erased.CustomerErasedUtc.Should().Be(later);
        (await check.Customers.AnyAsync(customer => customer.Id == juan.Customer, _cancellationToken)).Should().BeFalse();
        (await check.Inquiries.Where(inquiry => inquiry.ClientId == client).Select(inquiry => inquiry.Email).ToListAsync(_cancellationToken)).Should().Equal("maria@example.com");
        (await check.Appointments.SingleAsync(appointment => appointment.Id == otherJuan.Id, _cancellationToken)).CustomerName.Should().Be("Juan dela Cruz");
        (await check.Customers.CountAsync(customer => customer.ClientId == other.Id, _cancellationToken)).Should().Be(1);
    }

    [Fact]
    public async Task A_refused_erasure_changes_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var (client, saved, juan) = await ClientWithJuanAsync(data);
        await AddMessageAsync(data, client, saved.BranchId, "juan@example.com");

        var outcome = await data.ForClient<ICustomerDataStore>(client).EraseAsync(juan.Customer, found =>
        {
            found.Appointments[0].Cancel(CancelledBy.Business, DateTimeOffset.UtcNow);
            return Result.Failure("No.");
        }, _cancellationToken);

        outcome!.Error.Should().Be("No.");
        var unchanged = (await data.ForClient<ICustomerDataStore>(client).LoadAsync(juan.Customer, _cancellationToken))!;
        unchanged.Appointments.Should().ContainSingle().Which.Status.Should().Be(AppointmentStatus.Confirmed);
        unchanged.Inquiries.Should().ContainSingle();
    }

    [Fact]
    public async Task An_unknown_customer_is_not_found()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<ICustomerDataStore>(client.Id);

        (await store.LoadAsync(Guid.CreateVersion7(), _cancellationToken)).Should().BeNull();
        (await store.EraseAsync(Guid.CreateVersion7(), _ => Result.Success, _cancellationToken)).Should().BeNull();
    }

    private async Task<(Guid Client, CatalogIsolationTests.SavedCatalog Saved, (Guid Customer, Guid Appointment) Juan)> ClientWithJuanAsync(DataAccess data)
    {
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var (confirmed, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        return (client.Id, saved, (confirmed.CustomerId!.Value, confirmed.Id));
    }

    private async Task AddMessageAsync(DataAccess data, Guid clientId, Guid branchId, string email) =>
        await data.ForClient<IAppointmentStore>(clientId).AddInquiryAsync(
            Inquiry.ForMessage(branchId, "Someone", email, null, "Hello", DateTimeOffset.UtcNow), _cancellationToken);
}
