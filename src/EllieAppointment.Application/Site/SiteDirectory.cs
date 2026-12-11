using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Application.Site;

/// <param name="BusinessName">The client's name.</param>
/// <param name="TimeZone">The client's IANA time zone; times on the site are in it.</param>
/// <param name="Branches">Active branches, by name.</param>
/// <param name="Services">Every service customers can book at some branch, by name, without staff.</param>
/// <param name="Look">The client's design, colors, text, and pictures.</param>
/// <param name="LatestPosts">The newest published posts; none while the Posts module is off.</param>
public sealed record SiteOverview(
    string BusinessName,
    string TimeZone,
    IReadOnlyList<SiteBranch> Branches,
    IReadOnlyList<SiteService> Services,
    SiteLook Look,
    IReadOnlyList<SitePostSummary> LatestPosts)
{
    public const int LatestPostCount = 3;

    /// <summary>The site links to its posts once there is one to read.</summary>
    public bool HasPosts => LatestPosts.Count > 0;

    /// <summary>Some branch has a service customers can book online.</summary>
    public bool TakesAppointments => Branches.Any(branch => branch.Services.Count > 0);

    /// <summary>For search engines and shared links: the start of the home page's own text, else a plain line.</summary>
    public string Description => Look.Texts.HeroText is { Length: > 0 } text
        ? PostText.Excerpt(text, SitePosts.ExcerptLength)
        : TakesAppointments ? $"Make an appointment with {BusinessName} online." : BusinessName;

    public SiteBranch? FindBranch(string? slug) => Branches.SingleOrDefault(branch => branch.Slug == slug);
}

/// <param name="Id">The branch.</param>
/// <param name="Name">Its name.</param>
/// <param name="Slug">Its part of the direct link, <c>/appointment/{slug}</c>.</param>
/// <param name="Address">One line, or null.</param>
/// <param name="Phone">Or null.</param>
/// <param name="Email">Or null.</param>
/// <param name="Services">What customers can book there, by name, each with the staff who perform it there.</param>
public sealed record SiteBranch(Guid Id, string Name, string Slug, string? Address, string? Phone, string? Email, IReadOnlyList<SiteService> Services)
{
    public SiteService? FindService(Guid serviceId) => Services.SingleOrDefault(service => service.Id == serviceId);
}

/// <param name="Id">The service.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">Plain text, or null.</param>
/// <param name="Duration">"45 min".</param>
/// <param name="Price">"PHP 350", or null when not shown.</param>
/// <param name="Staff">By name; empty in <see cref="SiteOverview.Services"/>.</param>
public sealed record SiteService(Guid Id, string Name, string? Description, string Duration, string? Price, IReadOnlyList<SiteStaff> Staff)
{
    public SiteStaff? FindStaff(Guid staffId) => Staff.SingleOrDefault(member => member.Id == staffId);
}

/// <param name="Id">The staff member.</param>
/// <param name="Name">Their name.</param>
/// <param name="Bio">Plain text, or null.</param>
/// <param name="PhotoVersion">Changes with each photo; null without one.</param>
public sealed record SiteStaff(Guid Id, string Name, string? Bio, string? PhotoVersion);

/// <summary>
/// What the current client's public site shows: branches, services, and staff that customers can choose, and the
/// newest posts, in the client's own design.
/// </summary>
public sealed class SiteDirectory(ICatalogStore catalogStore, IThemeStore themeStore, SitePosts posts)
{
    /// <returns>Null without a current client.</returns>
    public async Task<SiteOverview?> LoadAsync(CancellationToken cancellationToken)
    {
        if (await catalogStore.LoadAsync(cancellationToken) is not { } loaded || await themeStore.LoadAsync(cancellationToken) is not { } theme)
        {
            return null;
        }

        var catalog = loaded.Catalog;
        var branches = catalog.Branches
            .Where(branch => branch.IsActive)
            .OrderBy(branch => branch.Name)
            .Select(branch => new SiteBranch(
                branch.Id,
                branch.Name,
                branch.Slug,
                Address(branch),
                branch.Phone,
                branch.Email,
                catalog.BookableServices(branch.Id)
                    .OrderBy(service => service.Name)
                    .Select(service => ToSite(service, loaded.Currency, catalog.QualifiedStaff(branch.Id, service.Id)))
                    .ToList()))
            .ToList();
        var services = branches
            .SelectMany(branch => branch.Services)
            .DistinctBy(service => service.Id)
            .OrderBy(service => service.Name)
            .Select(service => service with { Staff = [] })
            .ToList();
        var latestPosts = await posts.LatestAsync(SiteOverview.LatestPostCount, loaded.TimeZone, cancellationToken);
        return new SiteOverview(loaded.BusinessName, loaded.TimeZone, branches, services, SiteLook.From(theme), latestPosts);
    }

    private static SiteService ToSite(Service service, string currency, IEnumerable<Staff> staff) =>
        new(
            service.Id,
            service.Name,
            service.Description,
            AppointmentText.Duration(service.DurationMinutes),
            service.Price is { } price ? AppointmentText.Price(price, currency) : null,
            staff.OrderBy(member => member.Name)
                .Select(member => new SiteStaff(member.Id, member.Name, member.Bio, member.PhotoKey is null ? null : member.PhotoUpdatedUtc?.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .ToList());

    private static string? Address(Branch branch)
    {
        var parts = new[] { branch.AddressLine, branch.City, branch.Province, branch.PostalCode }.Where(part => !string.IsNullOrWhiteSpace(part)).ToList();
        return parts.Count > 0 ? string.Join(", ", parts) : null;
    }
}
