using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>The admin lists on the real database: only the branches asked about, and the filters as SQL.</summary>
public sealed class AppointmentQueryStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Appointments_are_listed_only_for_the_branches_asked_about_with_filters()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var main = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var cebu = await AddBranchWithStaffAsync(data, client.Id);
        var (atMain, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, main);
        var hold = await AppointmentTestData.AddHoldAsync(data, client.Id, main, AppointmentTestData.Start.AddHours(2), AppointmentTestData.Juan with { Name = "Maria 50% Santos", Email = "maria@example.com" });
        await AppointmentTestData.AddConfirmedAsync(data, client.Id, cebu);
        var queries = data.ForClient<IAppointmentQueries>(client.Id);

        (await queries.ListAsync(new AppointmentFilter([main.BranchId]), _cancellationToken)).Select(row => row.Id).Should().Equal(atMain.Id, hold.Id);
        (await queries.ListAsync(new AppointmentFilter([]), _cancellationToken)).Should().BeEmpty();
        (await queries.ListAsync(new AppointmentFilter([main.BranchId], Statuses: [AppointmentStatus.Unverified]), _cancellationToken)).Select(row => row.Id).Should().Equal(hold.Id);
        (await queries.ListAsync(new AppointmentFilter([main.BranchId], Search: "50%"), _cancellationToken)).Select(row => row.Id).Should().Equal(hold.Id);
        (await queries.ListAsync(new AppointmentFilter([main.BranchId], Search: "%"), _cancellationToken)).Select(row => row.Id).Should().Equal([hold.Id], "% matches only itself");
        (await queries.ListAsync(new AppointmentFilter([main.BranchId], StartFrom: AppointmentTestData.Start.AddHours(1)), _cancellationToken)).Select(row => row.Id).Should().Equal(hold.Id);
        var listed = (await queries.ListAsync(new AppointmentFilter([main.BranchId], CustomerId: atMain.CustomerId), _cancellationToken)).Should().ContainSingle().Subject;
        listed.Services.Should().ContainSingle().Which.ServiceName.Should().Be("Haircut");
    }

    [Fact]
    public async Task Customers_are_listed_with_their_appointments_at_the_branches_asked_about()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var main = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var cebu = await AddBranchWithStaffAsync(data, client.Id);
        await AppointmentTestData.AddConfirmedAsync(data, client.Id, main);
        await AppointmentTestData.AddConfirmedAsync(data, client.Id, cebu, AppointmentTestData.Start.AddDays(1));
        await AppointmentTestData.AddHoldAsync(data, client.Id, cebu, AppointmentTestData.Start.AddDays(2), AppointmentTestData.Juan with { Email = "maria@example.com" });
        var queries = data.ForClient<IAppointmentQueries>(client.Id);

        var everywhere = (await queries.ListCustomersAsync([main.BranchId, cebu.BranchId], null, 100, _cancellationToken)).Should().ContainSingle("Maria never entered her code").Subject;
        everywhere.Should().BeEquivalentTo(new { Email = "juan@example.com", Appointments = 2, LastStartUtc = AppointmentTestData.Start.AddDays(1) });
        (await queries.ListCustomersAsync([main.BranchId], null, 100, _cancellationToken)).Should().ContainSingle().Which.Appointments.Should().Be(1);
        (await queries.ListCustomersAsync([main.BranchId], "JUAN", 100, _cancellationToken)).Should().ContainSingle();
        (await queries.ListCustomersAsync([main.BranchId], "maria", 100, _cancellationToken)).Should().BeEmpty();
        (await queries.ListCustomersAsync([], null, 100, _cancellationToken)).Should().BeEmpty();
        (await queries.FindCustomerAsync(everywhere.Id, _cancellationToken))!.Name.Should().Be("Juan dela Cruz");
    }

    private static async Task<CatalogIsolationTests.SavedCatalog> AddBranchWithStaffAsync(DataAccess data, Guid clientId)
    {
        await using var system = await data.SystemAsync(TestContext.Current.CancellationToken);
        var service = system.Services.First(candidate => candidate.ClientId == clientId);
        var branch = new Branch("Cebu", $"cebu-{Guid.NewGuid():N}"[..20], DataAccess.Now);
        var member = new Staff(branch.Id, "Ben", DataAccess.Now);
        var offered = new BranchService(branch.Id, service.Id, DataAccess.Now);
        var performs = new StaffService(member.Id, service.Id, DataAccess.Now);
        foreach (var entity in new Domain.ClientOwnedEntity[] { branch, member, offered, performs })
        {
            entity.AssignToClient(clientId);
        }

        system.AddRange(branch, member, offered, performs);
        await system.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new CatalogIsolationTests.SavedCatalog(branch.Id, service.Id, member.Id);
    }
}
