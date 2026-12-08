using EllieAppointment.Infrastructure.SuperAdmin;
using EllieAppointment.Infrastructure.Tests.Appointments;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;

namespace EllieAppointment.Infrastructure.Tests.SuperAdmin;

/// <summary>The super-admin's export reads one client's data and nothing of another's.</summary>
public sealed class ClientDataExportStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_clients_own_branches_customers_and_appointments_are_read()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var other = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var otherSaved = await CatalogIsolationTests.AddCatalogAsync(data, other.Id);
        var (confirmed, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        await AppointmentTestData.AddConfirmedAsync(data, other.Id, otherSaved);

        var export = (await new ClientDataExportStore(data.SystemFactory).LoadAsync(client.Id, _cancellationToken))!;

        export.ClientName.Should().Be(client.Name);
        export.Branches.Should().ContainSingle();
        export.Customers.Should().ContainSingle().Which.Email.Should().Be("juan@example.com");
        var appointment = export.Appointments.Should().ContainSingle().Subject;
        appointment.Should().BeEquivalentTo(new { confirmed.StartUtc, ServiceName = "Haircut", BranchName = "Main" });
        appointment.StaffName.Should().NotBeEmpty();
        (await new ClientDataExportStore(data.SystemFactory).LoadAsync(Guid.NewGuid(), _cancellationToken)).Should().BeNull();
    }
}
