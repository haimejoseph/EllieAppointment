using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Demo clients for local development: <c>demo1</c> with one branch and <c>demo2</c> with two, each on
/// <c>{slug}.{root domain}</c>. Development only; never part of a migration, so demo data cannot reach production.
/// A client that already exists (by slug) is left as it is, so this can run at every start.
/// </summary>
public sealed class DemoDataSeeder(ISystemDbContextFactory systemDbContextFactory, TimeProvider timeProvider)
{
    private sealed record DemoBranch(string Name, string Slug, string AddressLine, string City, string Province, string Phone);

    private sealed record DemoClient(string Slug, string Name, DemoBranch[] Branches);

    private static readonly DemoClient[] _demoClients =
    [
        new("demo1", "Demo Beauty Salon",
        [
            new("Makati", "makati", "100 Ayala Avenue", "Makati", "Metro Manila", "+63 2 8123 4567"),
        ]),
        new("demo2", "Demo Dental Clinic",
        [
            new("Quezon City", "quezon-city", "25 Tomas Morato Avenue", "Quezon City", "Metro Manila", "+63 2 8765 4321"),
            new("Cebu", "cebu", "8 Osmeña Boulevard", "Cebu City", "Cebu", "+63 32 234 5678"),
        ]),
    ];

    public async Task SeedAsync(string rootDomain, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        var slugs = _demoClients.Select(demo => demo.Slug).ToList();
        var existing = await context.Clients.Where(client => slugs.Contains(client.Slug)).Select(client => client.Slug).ToListAsync(cancellationToken);

        foreach (var demo in _demoClients.Where(demo => !existing.Contains(demo.Slug)))
        {
            var client = new Client(demo.Name, demo.Slug, now);
            context.Clients.Add(client);

            var domain = new ClientDomain($"{demo.Slug}.{rootDomain}", now, isPrimary: true, isVerified: true);
            domain.AssignToClient(client.Id);
            context.ClientDomains.Add(domain);

            foreach (var demoBranch in demo.Branches)
            {
                var branch = new Branch(demoBranch.Name, demoBranch.Slug, now);
                branch.AssignToClient(client.Id);
                branch.SetAddress(demoBranch.AddressLine, demoBranch.City, demoBranch.Province, postalCode: null);
                branch.SetContact(demoBranch.Phone, $"{demoBranch.Slug}@{demo.Slug}.example");
                context.Branches.Add(branch);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
