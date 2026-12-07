using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Tests.Shared;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

public sealed class DemoDataSeederTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Seeding_twice_creates_demo1_with_one_branch_and_demo2_with_two()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = await TestDatabase.CreateAsync(postgres.ConnectionString, cancellationToken);
        await using var data = new DataAccess(database);
        var seeder = new DemoDataSeeder(data.SystemFactory, new FixedTimeProvider(DataAccess.Now));

        await seeder.SeedAsync("localhost", cancellationToken);
        await seeder.SeedAsync("localhost", cancellationToken);

        await using var system = await data.SystemAsync(cancellationToken);
        var clients = await system.Clients.OrderBy(client => client.Slug).ToListAsync(cancellationToken);
        clients.Select(client => client.Slug).Should().Equal("demo1", "demo2");
        (await system.ClientDomains.OrderBy(domain => domain.Hostname).Select(domain => domain.Hostname).ToListAsync(cancellationToken))
            .Should().Equal("demo1.localhost", "demo2.localhost");
        (await system.Branches.CountAsync(branch => branch.ClientId == clients[0].Id, cancellationToken)).Should().Be(1);
        (await system.Branches.CountAsync(branch => branch.ClientId == clients[1].Id, cancellationToken)).Should().Be(2);
        clients.Select(client => client.BranchLimit).Should().Equal(1, 2);
        (await system.Services.CountAsync(service => service.ClientId == clients[0].Id, cancellationToken)).Should().Be(4);
        (await system.Services.CountAsync(service => service.ClientId == clients[1].Id, cancellationToken)).Should().Be(4);
        (await system.Staff.CountAsync(member => member.ClientId == clients[0].Id, cancellationToken)).Should().Be(3);
        (await system.Staff.CountAsync(member => member.ClientId == clients[1].Id, cancellationToken)).Should().Be(3);
        (await system.BranchHours.CountAsync(hours => hours.ClientId == clients[0].Id, cancellationToken)).Should().Be(6, "the salon opens Monday to Saturday");
        (await system.BranchHours.CountAsync(hours => hours.ClientId == clients[1].Id, cancellationToken))
            .Should().Be((5 * 2) + 1 + (6 * 2), "Quezon City has a lunch break on weekdays and a half Saturday; Cebu a lunch break Monday to Saturday");
        (await system.Staff.Where(member => member.HasOwnHours).OrderBy(member => member.Name).Select(member => member.Name).ToListAsync(cancellationToken))
            .Should().Equal("Carlo Reyes", "Dr. Jose Garcia");
        (await system.StaffHours.CountAsync(cancellationToken)).Should().Be(5 + (3 * 2));
    }

    [Fact]
    public async Task A_demo_client_from_before_hours_existed_gets_the_demo_hours()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = await TestDatabase.CreateAsync(postgres.ConnectionString, cancellationToken);
        await using var data = new DataAccess(database);
        var seeder = new DemoDataSeeder(data.SystemFactory, new FixedTimeProvider(DataAccess.Now));
        await seeder.SeedAsync("localhost", cancellationToken);
        await using (var cleanup = await data.SystemAsync(cancellationToken))
        {
            await cleanup.StaffHours.ExecuteDeleteAsync(cancellationToken);
            await cleanup.BranchHours.ExecuteDeleteAsync(cancellationToken);
            await cleanup.Staff.ExecuteUpdateAsync(setters => setters.SetProperty(member => member.HasOwnHours, false), cancellationToken);
        }

        await seeder.SeedAsync("localhost", cancellationToken);

        await using var system = await data.SystemAsync(cancellationToken);
        (await system.BranchHours.CountAsync(cancellationToken)).Should().Be(6 + 11 + 12);
        (await system.StaffHours.CountAsync(cancellationToken)).Should().Be(11);
        (await system.Staff.CountAsync(member => member.HasOwnHours, cancellationToken)).Should().Be(2);
        (await system.Services.CountAsync(cancellationToken)).Should().Be(8, "the services were already there");
    }

    [Fact]
    public async Task A_demo_client_from_before_services_existed_gets_the_demo_services_and_staff()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = await TestDatabase.CreateAsync(postgres.ConnectionString, cancellationToken);
        await using var data = new DataAccess(database);
        var seeder = new DemoDataSeeder(data.SystemFactory, new FixedTimeProvider(DataAccess.Now));
        await seeder.SeedAsync("localhost", cancellationToken);
        await using (var cleanup = await data.SystemAsync(cancellationToken))
        {
            await cleanup.StaffServices.ExecuteDeleteAsync(cancellationToken);
            await cleanup.BranchServices.ExecuteDeleteAsync(cancellationToken);
            await cleanup.Staff.ExecuteDeleteAsync(cancellationToken);
            await cleanup.Services.ExecuteDeleteAsync(cancellationToken);
        }

        await seeder.SeedAsync("localhost", cancellationToken);

        await using var system = await data.SystemAsync(cancellationToken);
        (await system.Services.CountAsync(cancellationToken)).Should().Be(8);
        (await system.Staff.CountAsync(cancellationToken)).Should().Be(6);
        (await system.BranchServices.CountAsync(cancellationToken)).Should().Be(4 + 3 * 2 + 1, "demo2 offers three services at both branches and one at Quezon City only");
    }
}
