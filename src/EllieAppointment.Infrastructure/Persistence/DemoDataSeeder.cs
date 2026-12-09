using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Posts;
using Microsoft.EntityFrameworkCore;
using static System.DayOfWeek;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Demo clients for local development, one on each of the three designs: <c>demo1</c> (Elegant, one branch),
/// <c>demo2</c> (Fresh, two branches), and <c>demo3</c> (Bold, one branch), each on <c>{slug}.{root domain}</c>, with
/// a few services, staff, opening hours, the site's text and contact details, and the Posts module with two
/// published posts and a draft. Development only; never part of a
/// migration, so demo data cannot reach production. A client that already exists (by slug) is left as it is, except
/// that a demo client without any services gets the demo services and staff, one without any opening hours gets the
/// demo hours, one without a saved design gets the demo design, and one from before posts (module off, no posts)
/// gets the module and the demo posts, so older local databases catch up.
/// </summary>
public sealed class DemoDataSeeder(ISystemDbContextFactory systemDbContextFactory, TimeProvider timeProvider)
{
    private sealed record DemoBranch(string Name, string Slug, string AddressLine, string City, string Province, string Phone, WeeklyHours Hours);

    /// <summary>A demo service, offered at the branches in <c>BranchSlugs</c>, or at every branch when that is null.</summary>
    private sealed record DemoService(string Name, int Minutes, decimal? Price, int BufferAfterMinutes, string Description, string[]? BranchSlugs = null);

    /// <summary>A demo staff member; <c>OwnHours</c> null means they work whenever the branch is open.</summary>
    private sealed record DemoStaff(string Name, string BranchSlug, string Bio, string[] Services, WeeklyHours? OwnHours = null);

    private sealed record DemoLook(SiteDesign Design, ThemeTexts Texts, ThemeContact Contact);

    private sealed record DemoClient(string Slug, string Name, DemoLook Look, DemoBranch[] Branches, DemoService[] Services, DemoStaff[] Staff);

    private static readonly DemoClient[] _demoClients =
    [
        new("demo1", "Demo Beauty Salon",
            new(SiteDesign.Elegant,
                new("Unhurried care, beautiful results",
                    "Hair, nails, and spa treatments in the heart of Makati.",
                    "A quiet place to look after yourself",
                    "We opened in 2015 with two chairs and one idea: give every guest our full attention.\nToday our team of stylists and therapists still takes the time to listen first."),
                new("+63 917 555 0101", "hello@demo1.example", "https://facebook.com/demobeautysalon", "https://instagram.com/demobeautysalon")),
        [
            new("Makati", "makati", "100 Ayala Avenue", "Makati", "Metro Manila", "+63 2 8123 4567",
                Week(On(Through(Monday, Saturday), "09:00-18:00"))),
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
            new("Carlo Reyes", "makati", "Color specialist.", ["Hair color"], Week(On(Through(Tuesday, Saturday), "12:00-18:00"))),
        ]),
        new("demo2", "Demo Dental Clinic",
            new(SiteDesign.Fresh,
                new("Healthy smiles for the whole family",
                    "Check-ups, cleaning, and braces in Quezon City and Cebu.",
                    "Gentle dentistry",
                    "Our dentists explain every step before they start, and we keep our clinics calm and spotless.\nChildren are welcome from their first tooth."),
                new("+63 2 8765 4321", "care@demo2.example", "https://facebook.com/demodentalclinic", null)),
        [
            new("Quezon City", "quezon-city", "25 Tomas Morato Avenue", "Quezon City", "Metro Manila", "+63 2 8765 4321",
                Week(On(Through(Monday, Friday), "09:00-12:00", "13:00-17:00"), On([Saturday], "09:00-12:00"))),
            new("Cebu", "cebu", "8 Osmeña Boulevard", "Cebu City", "Cebu", "+63 32 234 5678",
                Week(On(Through(Monday, Saturday), "08:00-12:00", "13:00-17:00"))),
        ],
        [
            new("Consultation", 30, 500m, 0, "Check-up and treatment plan."),
            new("Teeth cleaning", 60, 1500m, 10, "Scaling and polishing."),
            new("Tooth extraction", 45, 2000m, 15, "Simple extraction with local anesthesia."),
            new("Braces consultation", 30, null, 0, "Assessment for braces; the price depends on the case.", ["quezon-city"]),
        ],
        [
            new("Dr. Maria Lopez", "quezon-city", "General dentist and orthodontist.", ["Consultation", "Teeth cleaning", "Tooth extraction", "Braces consultation"]),
            new("Dr. Jose Garcia", "quezon-city", "General dentist.", ["Consultation", "Teeth cleaning"],
                Week(On([Monday, Wednesday, Friday], "09:00-12:00", "13:00-17:00"))),
            new("Dr. Ana Villanueva", "cebu", "General dentist.", ["Consultation", "Teeth cleaning", "Tooth extraction"]),
        ]),
        new("demo3", "Demo Barber Shop",
            new(SiteDesign.Bold,
                new("Sharp cuts. No waiting.",
                    "Book your chair online and walk straight in.",
                    "Old-school barbering",
                    "Hot towels, straight razors, and a good conversation.\nOur barbers have been cutting hair in Pasig for over twenty years."),
                new("+63 917 555 0303", null, null, "https://instagram.com/demobarbershop")),
        [
            new("Pasig", "pasig", "12 Kapitolyo Street", "Pasig", "Metro Manila", "+63 2 8555 0303",
                Week(On(Through(Tuesday, Saturday), "10:00-20:00"), On([Sunday], "10:00-16:00"))),
        ],
        [
            new("Haircut", 30, 300m, 0, "Cut and style, with a hot towel."),
            new("Beard trim", 20, 200m, 0, "Shape and line-up."),
            new("Hot towel shave", 40, 400m, 5, "Straight-razor shave with hot towels."),
        ],
        [
            new("Rico Mendoza", "pasig", "Master barber.", ["Haircut", "Beard trim", "Hot towel shave"]),
            new("Paolo Dizon", "pasig", "Fades and modern cuts.", ["Haircut", "Beard trim"]),
        ]),
    ];

    public async Task SeedAsync(string rootDomain, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        var slugs = _demoClients.Select(demo => demo.Slug).ToList();
        var existing = await context.Clients.Where(client => slugs.Contains(client.Slug)).ToDictionaryAsync(client => client.Slug, cancellationToken);
        var withServices = await context.Services.Select(service => service.ClientId).Distinct().ToListAsync(cancellationToken);
        var withHours = await context.BranchHours.Select(hours => hours.ClientId).Distinct().ToListAsync(cancellationToken);
        var withTheme = await context.ClientThemes.Select(theme => theme.ClientId).ToListAsync(cancellationToken);
        var withPosts = await context.Posts.Select(post => post.ClientId).Distinct().ToListAsync(cancellationToken);

        foreach (var demo in _demoClients)
        {
            if (existing.TryGetValue(demo.Slug, out var client))
            {
                var branches = await context.Branches.Where(branch => branch.ClientId == client.Id).ToListAsync(cancellationToken);
                var staff = await context.Staff.Where(member => member.ClientId == client.Id).ToListAsync(cancellationToken);
                if (!withServices.Contains(client.Id))
                {
                    staff.AddRange(AddCatalog(context, client, demo, branches, now));
                }

                if (!withHours.Contains(client.Id))
                {
                    AddHours(context, client, demo, branches, staff, now);
                }

                if (!withTheme.Contains(client.Id))
                {
                    AddTheme(context, client, demo, now);
                }

                if (!client.PostsEnabled && !withPosts.Contains(client.Id))
                {
                    AddPosts(context, client, now);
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
            var newStaff = AddCatalog(context, client, demo, newBranches, now);
            AddHours(context, client, demo, newBranches, newStaff, now);
            AddTheme(context, client, demo, now);
            AddPosts(context, client, now);
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    /// <returns>The staff added.</returns>
    private static List<Staff> AddCatalog(SystemDbContext context, Client client, DemoClient demo, List<Branch> branches, DateTimeOffset now)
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

        var staff = new List<Staff>();
        foreach (var demoStaff in demo.Staff.Where(demoStaff => branchIds.ContainsKey(demoStaff.BranchSlug)))
        {
            var member = catalog.AddStaff(branchIds[demoStaff.BranchSlug], demoStaff.Name, now).Value!;
            member.SetBio(demoStaff.Bio);
            catalog.SetStaffServices(member.Id, demoStaff.Services.Select(name => serviceIds[name]).ToList(), now);
            staff.Add(member);
        }

        context.AddRange(catalog.Added);
        return staff;
    }

    private static void AddTheme(SystemDbContext context, Client client, DemoClient demo, DateTimeOffset now)
    {
        var theme = new ClientTheme(demo.Look.Design, now);
        theme.AssignToClient(client.Id);
        theme.SetTexts(demo.Look.Texts);
        theme.SetContact(demo.Look.Contact);
        context.ClientThemes.Add(theme);
    }

    /// <summary>Switches the Posts module on with two published posts, using the text format, and a draft.</summary>
    private static void AddPosts(SystemDbContext context, Client client, DateTimeOffset now)
    {
        client.SetPostsModule(true, storageMegabytes: null);
        Post Add(string title, string slug, string body, int daysAgo, bool published)
        {
            var written = now.AddDays(-daysAgo);
            var post = new Post(title, slug, body, written);
            post.AssignToClient(client.Id);
            if (published)
            {
                post.Publish(written);
            }

            context.Posts.Add(post);
            return post;
        }

        Add("Book your appointment online", "book-your-appointment-online", $"""
            You can now make an appointment with {client.Name} online, at any time of day.

            ## How it works
            - Choose a branch, a service, and a time
            - Enter the code we email you
            - That's it: your appointment is **confirmed**

            Need to change it? Use the link in your confirmation email.
            """, daysAgo: 12, published: true);
        Add("Holiday opening hours", "holiday-opening-hours", """
            We are open as usual over the holidays, except on **25 December** and **1 January**.

            The days before Christmas fill up fast, so *book early*. Happy holidays!
            """, daysAgo: 3, published: true);
        Add("New services coming soon", "new-services-coming-soon", "A draft: only you can see it until you publish it.", daysAgo: 1, published: false);
    }

    /// <summary>The demo opening hours of each branch, and own hours for the staff who have them, matched by name.</summary>
    private static void AddHours(SystemDbContext context, Client client, DemoClient demo, List<Branch> branches, List<Staff> staff, DateTimeOffset now)
    {
        var schedule = new ClientSchedule(client.Id, client.TimeZone, branches, staff, [], [], [], [], [], []);
        foreach (var branch in branches)
        {
            if (demo.Branches.FirstOrDefault(demoBranch => demoBranch.Slug == branch.Slug) is { } demoBranch)
            {
                Require(schedule.SetOpeningHours(branch.Id, demoBranch.Hours, now));
            }
        }

        foreach (var member in staff)
        {
            var branchSlug = branches.Single(branch => branch.Id == member.BranchId).Slug;
            if (demo.Staff.FirstOrDefault(demoStaff => demoStaff.Name == member.Name && demoStaff.BranchSlug == branchSlug)?.OwnHours is { } ownHours)
            {
                Require(schedule.SetStaffHours(member.Id, ownHours, now));
            }
        }

        context.AddRange(schedule.Added);

        static void Require(Domain.Result result)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"The demo hours are invalid: {result.Error}");
            }
        }
    }

    private static DayOfWeek[] Through(DayOfWeek first, DayOfWeek last) =>
        Enumerable.Range((int)first, last - first + 1).Select(day => (DayOfWeek)day).ToArray();

    /// <summary>Each of the clock ranges, such as <c>"09:00-12:00"</c>, on each of the days.</summary>
    private static IEnumerable<WeeklyRange> On(DayOfWeek[] days, params string[] ranges) =>
        days.SelectMany(day => ranges.Select(range => range.Split('-')).Select(parts => new WeeklyRange(day, TimeOfDayRange.Parse(parts[0], parts[1]))));

    private static WeeklyHours Week(params IEnumerable<WeeklyRange>[] parts) => WeeklyHours.From(parts.SelectMany(part => part));
}
