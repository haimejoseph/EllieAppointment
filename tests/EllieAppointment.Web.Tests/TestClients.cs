using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests;

internal sealed record TestClient(Client Client, string Hostname, Guid MainBranchId);

internal static class TestClients
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);

    /// <summary>A new client with one hostname (<c>{slug}.localhost</c>) and one branch.</summary>
    public static async Task<TestClient> CreateAsync(WebAppFactory app, string name, bool verified, CancellationToken cancellationToken)
    {
        var slug = $"c{Guid.NewGuid():N}"[..20];
        var client = new Client(name, slug, _now);
        var domain = new ClientDomain($"{slug}.localhost", _now, isPrimary: true, isVerified: verified);
        domain.AssignToClient(client.Id);
        var branch = new Branch("Main", "main", _now);
        branch.AssignToClient(client.Id);

        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(cancellationToken);
        context.AddRange(client, domain, branch);
        await context.SaveChangesAsync(cancellationToken);

        return new TestClient(client, domain.Hostname, branch.Id);
    }

    public static HttpClient CreateClientFor(this WebApplicationFactory<Program> app, string host) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{host}") });
}
