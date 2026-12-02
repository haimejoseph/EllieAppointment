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

        var clientId = await lookup.FindClientIdByVerifiedHostnameAsync($"{client.Slug}.localhost", _cancellationToken);

        clientId.Should().Be(client.Id);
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

        (await lookup.FindClientIdByVerifiedHostnameAsync(hostname, _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task An_unknown_hostname_finds_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var lookup = new ClientHostLookup(data.SystemFactory);

        (await lookup.FindClientIdByVerifiedHostnameAsync("nobody.localhost", _cancellationToken)).Should().BeNull();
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
}
