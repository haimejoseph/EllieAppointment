using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Catalog;

/// <summary>
/// Isolation tests for <see cref="Service"/>, <see cref="BranchService"/>, <see cref="Staff"/>, and
/// <see cref="StaffService"/>: the query filters, row-level security, and the client-carrying foreign keys that stop a
/// link between two clients' rows.
/// </summary>
public sealed class CatalogIsolationTests(PostgresFixture postgres)
{
    private static readonly string[] _tables = ["services", "branch_services", "staff", "staff_services"];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_sees_only_its_own_services_staff_and_links()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var catalogA = await AddCatalogAsync(data, clientA.Id);
        await AddCatalogAsync(data, clientB.Id);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Services.Select(service => service.Id).ToListAsync(_cancellationToken)).Should().Equal(catalogA.ServiceId);
        (await context.Staff.Select(member => member.Id).ToListAsync(_cancellationToken)).Should().Equal(catalogA.StaffId);
        (await context.BranchServices.ToListAsync(_cancellationToken)).Should().ContainSingle().Which.ClientId.Should().Be(clientA.Id);
        (await context.StaffServices.ToListAsync(_cancellationToken)).Should().ContainSingle().Which.ClientId.Should().Be(clientA.Id);
    }

    [Fact]
    public async Task Bypassing_the_filters_or_using_raw_SQL_still_shows_only_the_current_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await AddCatalogAsync(data, clientA.Id);
        await AddCatalogAsync(data, clientB.Id);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Services.IgnoreQueryFilters().Select(service => service.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.Staff.IgnoreQueryFilters().Select(member => member.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<Guid>(context, $"SELECT DISTINCT client_id FROM {table}", _cancellationToken)).Should().Equal([clientA.Id], table);
        }
    }

    [Fact]
    public async Task Without_a_client_nothing_is_visible()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await AddCatalogAsync(data, client.Id);

        await using var context = await data.ForClientAsync(null, _cancellationToken);

        (await context.Services.AnyAsync(_cancellationToken)).Should().BeFalse();
        (await context.Staff.AnyAsync(_cancellationToken)).Should().BeFalse();
        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<long>(context, $"SELECT count(*) FROM {table}", _cancellationToken)).Should().Equal([0L], table);
        }
    }

    [Fact]
    public async Task Rows_for_another_client_are_rejected_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var catalogB = await AddCatalogAsync(data, clientB.Id);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        var insertService = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO services (id, client_id, name, duration_minutes, buffer_before_minutes, buffer_after_minutes, is_active, created_utc) VALUES ({Guid.CreateVersion7()}, {clientB.Id}, 'Stolen', 30, 0, 0, true, {DataAccess.Now})",
            _cancellationToken);
        var insertStaff = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO staff (id, client_id, branch_id, name, is_active, created_utc) VALUES ({Guid.CreateVersion7()}, {clientB.Id}, {catalogB.BranchId}, 'Stolen', true, {DataAccess.Now})",
            _cancellationToken);

        (await insertService.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
        (await insertStaff.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
        (await context.Database.ExecuteSqlAsync($"UPDATE staff SET name = 'Hacked' WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
        (await context.Database.ExecuteSqlAsync($"DELETE FROM staff_services WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task A_link_to_another_clients_branch_service_or_staff_is_refused_even_by_the_system_role()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var catalogA = await AddCatalogAsync(data, clientA.Id);
        var catalogB = await AddCatalogAsync(data, clientB.Id);

        // Each link belongs to client A but points at one of client B's rows.
        object[] crossLinks =
        [
            WithClient(new BranchService(catalogB.BranchId, catalogA.ServiceId, DataAccess.Now), clientA.Id),
            WithClient(new BranchService(catalogA.BranchId, catalogB.ServiceId, DataAccess.Now), clientA.Id),
            WithClient(new Staff(catalogB.BranchId, "Moved in", DataAccess.Now), clientA.Id),
            WithClient(new StaffService(catalogB.StaffId, catalogA.ServiceId, DataAccess.Now), clientA.Id),
            WithClient(new StaffService(catalogA.StaffId, catalogB.ServiceId, DataAccess.Now), clientA.Id),
        ];

        foreach (var link in crossLinks)
        {
            await using var system = await data.SystemAsync(_cancellationToken);
            system.Add(link);
            var save = () => system.SaveChangesAsync(_cancellationToken);
            (await save.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<PostgresException>()
                .Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation, link.GetType().Name);
        }
    }

    internal sealed record SavedCatalog(Guid BranchId, Guid ServiceId, Guid StaffId);

    /// <summary>A service offered at the client's Main branch and one staff member there who performs it, through system access.</summary>
    internal static async Task<SavedCatalog> AddCatalogAsync(DataAccess data, Guid clientId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var system = await data.SystemAsync(cancellationToken);
        var branch = await system.Branches.FirstAsync(candidate => candidate.ClientId == clientId, cancellationToken);
        var service = WithClient(new Service("Haircut", 45, DataAccess.Now), clientId);
        var member = WithClient(new Staff(branch.Id, "Ana", DataAccess.Now), clientId);
        system.AddRange(
            service,
            member,
            WithClient(new BranchService(branch.Id, service.Id, DataAccess.Now), clientId),
            WithClient(new StaffService(member.Id, service.Id, DataAccess.Now), clientId));
        await system.SaveChangesAsync(cancellationToken);
        return new SavedCatalog(branch.Id, service.Id, member.Id);
    }

    private static T WithClient<T>(T entity, Guid clientId)
        where T : Domain.ClientOwnedEntity
    {
        entity.AssignToClient(clientId);
        return entity;
    }
}
