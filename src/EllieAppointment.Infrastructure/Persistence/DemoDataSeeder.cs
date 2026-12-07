using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Demo clients for local development: <c>demo1</c> with one branch and <c>demo2</c> with two, each on
/// <c>{slug}.{root domain}</c>, with a few services and staff. Development only; never part of a migration, so demo
/// data cannot reach production. A client that already exists (by slug) is left as it is, except that a demo client
/// without any services gets the demo services and staff, so older local databases catch up.
/// </summary>
public sealed class DemoDataSeeder(ISystemDbContextFactory systemDbContextFactory, TimeProvider timeProvider)
{
    private sealed record DemoBranch(string Name, string Slug, string AddressLine, string City, string Province, string Phone);

    /// <summary>A demo service, offered at the branches in <c>BranchSlugs</c>, or at every branch when that is null.</summary>
    private sealed record DemoService(string Name, int Minutes, decimal? Price, int BufferAfterMinutes, string Description, string[]? BranchSlugs = null);

    private sealed record DemoStaff(string Name, string BranchSlug, string Bio, string[] Services);

    private sealed record DemoClient(string Slug, string Name, DemoBranch[] Branches, DemoService[] Services, DemoStaff[] Staff);

    private static readonly DemoClient[] _demoClients =
    [
        new("demo1", "Demo Beauty Salon",
        [
            new("Makati", "makati", "100 Ayala Avenue", "Makati", "Metro Manila", "+63 2 8123 4567"),
        ],
        [
            new("Haircut", 45, 350m, 0, "Wash, cut, and blow-dry."),
            new("Hair color", 120, 1800m, 15, "Full color with a gloss treatment."),
            new("Manicure", 30, 250m, 0, "Classic manicure with polish."),
            new("Foot spa", 60, 450m, 10, "Soak, scrub, and massage."),
        ],
        [
            new("Ana Santos", "makati", "Senior stylist with ten years of experience.", ["Haircut", "Hair color"]),
            new("Bea Cruz", "makati", "Nail and spa specialist.", ["Haircut", "Manicure", "Foot spa"]),
            new("Carlo Reyes", "makati", "Color specialist.", ["Hair color"]),
        ]),
        new("demo2", "Demo Dental Clinic",
        [
            new("Quezon City", "quezon-city", "25 Tomas Morato Avenue", "Quezon City", "Metro Manila", "+63 2 8765 4321"),
            new("Cebu", "cebu", "8 Osmeña Boulevard", "Cebu City", "Cebu", "+63 32 234 5678"),
        ],
        [
            new("Consultation", 30, 500m, 0, "Check-up and treatment plan."),
            new("Teeth cleaning", 60, 1500m, 10, "Scaling and polishing."),
            new("Tooth extraction", 45, 2000m, 15, "Simple extraction with local anesthesia."),
            new("Braces consultation", 30, null, 0, "Assessment for braces; the price depends on the case.", ["quezon-city"]),
        ],
        [
            new("Dr. Maria Lopez", "quezon-city", "General dentist and orthodontist.", ["Consultation", "Teeth cleaning", "Tooth extraction", "Braces consultation"]),
            new("Dr. Jose Garcia", "quezon-city", "General dentist.", ["Consultation", "Teeth cleaning"]),
            new("Dr. Ana Villanueva", "cebu", "General dentist.", ["Consultation", "Teeth cleaning", "Tooth extraction"]),
        ]),
    ];

    public async Task SeedAsync(string rootDomain, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        var slugs = _demoClients.Select(demo => demo.Slug).ToList();
        var existing = await context.Clients.Where(client => slugs.Contains(client.Slug)).ToDictionaryAsync(client => client.Slug, cancellationToken);
        var withServices = await context.Services.Select(service => service.ClientId).Distinct().ToListAsync(cancellationToken);

        foreach (var demo in _demoClients)
        {
            if (existing.TryGetValue(demo.Slug, out var client))
            {
                if (!withServices.Contains(client.Id))
                {
                    var branches = await context.Branches.Where(branch => branch.ClientId == client.Id).ToListAsync(cancellationToken);
                    AddCatalog(context, client, demo, branches, now);
                }

                continue;
            }

            client = new Client(demo.Name, demo.Slug, now, branchLimit: demo.Branches.Length);
            context.Clients.Add(client);

            var domain = new ClientDomain($"{demo.Slug}.{rootDomain}", now, isPrimary: true, isVerified: true);
            domain.AssignToClient(client.Id);
            context.ClientDomains.Add(domain);

            var newBranches = demo.Branches.Select(demoBranch =>
            {
                var branch = new Branch(demoBranch.Name, demoBranch.Slug, now);
                branch.AssignToClient(client.Id);
                branch.SetAddress(demoBranch.AddressLine, demoBranch.City, demoBranch.Province, postalCode: null);
                branch.SetContact(demoBranch.Phone, $"{demoBranch.Slug}@{demo.Slug}.example");
                return branch;
            }).ToList();
            context.Branches.AddRange(newBranches);
            AddCatalog(context, client, demo, newBranches, now);
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private static void AddCatalog(SystemDbContext context, Client client, DemoClient demo, List<Branch> branches, DateTimeOffset now)
    {
        var catalog = new ServiceCatalog(client.Id, client.StaffLimit, branches, [], [], [], []);
        var branchIds = branches.ToDictionary(branch => branch.Slug, branch => branch.Id);

        var serviceIds = new Dictionary<string, Guid>();
        foreach (var demoService in demo.Services)
        {
            var service = catalog.AddService(demoService.Name, demoService.Minutes, now).Value!;
            service.SetPrice(demoService.Price);
            service.SetBuffers(0, demoService.BufferAfterMinutes);
            service.Describe(demoService.Description);
            var offeredAt = demoService.BranchSlugs?.Where(branchIds.ContainsKey).Select(slug => branchIds[slug]).ToList() ?? [.. branchIds.Values];
            catalog.OfferAt(service.Id, offeredAt, now);
            serviceIds[demoService.Name] = service.Id;
        }

        foreach (var demoStaff in demo.Staff.Where(demoStaff => branchIds.ContainsKey(demoStaff.BranchSlug)))
        {
            var member = catalog.AddStaff(branchIds[demoStaff.BranchSlug], demoStaff.Name, now).Value!;
            member.SetBio(demoStaff.Bio);
            catalog.SetStaffServices(member.Id, demoStaff.Services.Select(name => serviceIds[name]).ToList(), now);
        }

        context.AddRange(catalog.Added);
    }
}
