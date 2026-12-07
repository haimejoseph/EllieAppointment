using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

/// <summary>
/// The first isolation layer: EF Core query filters and save rules in <c>AppDbContext</c>.
/// Row-level security, the second layer, is tested in <see cref="RowLevelSecurityTests"/>.
/// </summary>
public sealed class ClientFilterTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_sees_only_its_own_client_domains_and_branches()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Clients.Select(client => client.Id).ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.ClientDomains.ToListAsync(_cancellationToken)).Should().OnlyContain(domain => domain.ClientId == clientA.Id).And.HaveCount(1);
        (await context.Branches.ToListAsync(_cancellationToken)).Should().OnlyContain(branch => branch.ClientId == clientA.Id).And.HaveCount(1);
        (await context.Branches.AnyAsync(branch => branch.ClientId == clientB.Id, _cancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_client_no_client_data_is_visible()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await data.CreateClientAsync(_cancellationToken);

        await using var context = await data.ForClientAsync(null, _cancellationToken);

        (await context.Clients.AnyAsync(_cancellationToken)).Should().BeFalse();
        (await context.ClientDomains.AnyAsync(_cancellationToken)).Should().BeFalse();
        (await context.Branches.AnyAsync(_cancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task A_new_row_is_saved_for_the_current_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var branch = new Branch("North", "north", DataAccess.Now);

        await using (var context = await data.ForClientAsync(client.Id, _cancellationToken))
        {
            context.Branches.Add(branch);
            await context.SaveChangesAsync(_cancellationToken);
        }

        branch.ClientId.Should().Be(client.Id);
        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Branches.SingleAsync(saved => saved.Id == branch.Id, _cancellationToken)).ClientId.Should().Be(client.Id);
    }

    [Fact]
    public async Task Saving_without_a_client_fails()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await using var context = await data.ForClientAsync(null, _cancellationToken);
        context.Branches.Add(new Branch("North", "north", DataAccess.Now));

        var save = () => context.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*without a current client*");
    }

    [Fact]
    public async Task Saving_a_row_for_another_client_fails()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);
        var branch = new Branch("North", "north", DataAccess.Now);
        branch.AssignToClient(clientB.Id);
        context.Branches.Add(branch);

        var save = () => context.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*for another client*");
    }

    [Fact]
    public async Task A_saved_row_cannot_move_to_another_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);
        var domain = await context.ClientDomains.SingleAsync(_cancellationToken);
        context.Entry(domain).Property(saved => saved.ClientId).CurrentValue = clientB.Id;

        var save = () => context.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*cannot move*");
    }

    [Fact]
    public async Task A_row_that_others_link_to_cannot_even_be_marked_as_moved()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);
        var branch = await context.Branches.SingleAsync(_cancellationToken);

        // The client id is part of the key that links point at, so EF Core refuses the change itself.
        var move = () => context.Entry(branch).Property(saved => saved.ClientId).CurrentValue = clientB.Id;

        move.Should().Throw<InvalidOperationException>().WithMessage("*part of a key*");
    }

    [Fact]
    public async Task Clients_cannot_be_created_inside_a_client_context()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        context.Clients.Add(new Client("Another", $"x{Guid.NewGuid():N}"[..20], DataAccess.Now));

        var save = () => context.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*system access*");
    }

    [Fact]
    public async Task Each_scope_gets_its_own_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);

        await using var contextA = await data.ForClientAsync(clientA.Id, _cancellationToken);
        await using var contextB = await data.ForClientAsync(clientB.Id, _cancellationToken);

        contextA.ClientId.Should().Be(clientA.Id);
        contextB.ClientId.Should().Be(clientB.Id);
        (await contextA.Clients.SingleAsync(_cancellationToken)).Id.Should().Be(clientA.Id);
        (await contextB.Clients.SingleAsync(_cancellationToken)).Id.Should().Be(clientB.Id);
    }

    [Fact]
    public async Task System_access_sees_every_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);

        await using var system = await data.SystemAsync(_cancellationToken);

        (await system.Clients.Select(client => client.Id).ToListAsync(_cancellationToken)).Should().Contain([clientA.Id, clientB.Id]);
        (await system.Branches.Select(branch => branch.ClientId).ToListAsync(_cancellationToken)).Should().Contain([clientA.Id, clientB.Id]);
    }

    [Fact]
    public async Task System_access_must_name_the_client_of_a_new_row()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await using var system = await data.SystemAsync(_cancellationToken);
        system.Branches.Add(new Branch("North", "north", DataAccess.Now));

        var save = () => system.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*AssignToClient*");
    }
}
