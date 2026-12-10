using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Hosting;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Hosting;

public sealed class ClientHostLookupTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_verified_hostname_finds_its_client()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var lookup = new ClientHostLookup(data.SystemFactory);

        var match = await lookup.FindByVerifiedHostnameAsync($"{client.Slug}.localhost", _cancellationToken);

        match.Should().Be(new ClientHostMatch(client.Id, IsActive: true));
    }

    [Fact]
    public async Task An_unverified_hostname_finds_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var hostname = $"book.{client.Slug}.example";
        var domain = new ClientDomain(hostname, DataAccess.Now, isPrimary: false, isVerified: false);
        domain.AssignToClient(client.Id);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            system.ClientDomains.Add(domain);
            await system.SaveChangesAsync(_cancellationToken);
        }

        var lookup = new ClientHostLookup(data.SystemFactory);

        (await lookup.FindByVerifiedHostnameAsync(hostname, _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task An_unknown_hostname_finds_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var lookup = new ClientHostLookup(data.SystemFactory);

        (await lookup.FindByVerifiedHostnameAsync("nobody.localhost", _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task A_hostname_cannot_belong_to_two_clients()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var duplicate = new ClientDomain($"{clientA.Slug}.localhost", DataAccess.Now, isPrimary: false, isVerified: true);
        duplicate.AssignToClient(clientB.Id);
        await using var system = await data.SystemAsync(_cancellationToken);
        system.ClientDomains.Add(duplicate);

        var save = () => system.SaveChangesAsync(_cancellationToken);

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task A_suspended_clients_hostname_is_found_as_inactive()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            var loaded = await system.Clients.SingleAsync(candidate => candidate.Id == client.Id, _cancellationToken);
            loaded.ChangeStatus(ClientStatus.Suspended, DateTimeOffset.UtcNow);
            await system.SaveChangesAsync(_cancellationToken);
        }

        var lookup = new ClientHostLookup(data.SystemFactory);

        (await lookup.FindByVerifiedHostnameAsync($"{client.Slug}.localhost", _cancellationToken)).Should().Be(new ClientHostMatch(client.Id, IsActive: false));
    }
}
