using System.Globalization;
using System.Xml.Linq;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Site;
using EllieAppointment.Web.Clients;

namespace EllieAppointment.Web.Site;

/// <summary>
/// A client's <c>/sitemap.xml</c> (home page, appointments, posts) and a <c>/robots.txt</c> that points to it, on the
/// client's own site only. Addresses use the host the request came to, which is one of the client's own domains.
/// </summary>
public static class SitemapEndpoints
{
    private static readonly XNamespace _sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";

    public static IEndpointRouteBuilder MapSitemap(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(SiteAreas.Sitemap, async (ClientContext client, CurrentSite site, SitePosts posts, HttpContext http) =>
        {
            if (client.HostKind != HostKind.Client || await site.LoadAsync(http.RequestAborted) is not { } overview)
            {
                return Results.NotFound();
            }

            var root = Root(http);
            XElement Entry(string path, DateTimeOffset? lastChanged = null) =>
                new(_sitemap + "url",
                    new XElement(_sitemap + "loc", root + path),
                    lastChanged is { } changed ? new XElement(_sitemap + "lastmod", changed.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null);

            var entries = new List<XElement> { Entry("/") };
            if (overview.TakesAppointments)
            {
                entries.Add(Entry(SiteAreas.Appointment));
            }

            var published = await posts.ForSitemapAsync(http.RequestAborted);
            if (published.Count > 0)
            {
                entries.Add(Entry(SiteAreas.Posts, published[0].UpdatedUtc));
                entries.AddRange(published.Select(post => Entry(SiteAreas.Post(post.Slug), post.UpdatedUtc)));
            }

            var document = new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement(_sitemap + "urlset", entries));
            http.Response.Headers.CacheControl = "public, max-age=3600";
            return Results.Text(document.Declaration + "\n" + document.Root, "application/xml; charset=utf-8");
        }).CacheOutput(SiteOutputCache.PolicyName);

        endpoints.MapGet(SiteAreas.Robots, (ClientContext client, HttpContext http) =>
        {
            if (client.HostKind != HostKind.Client)
            {
                return Results.NotFound();
            }

            // Private links and code pages are personal; search engines have no reason to visit them.
            var robots = $"""
                User-agent: *
                Disallow: {SiteAreas.MyAppointment}/
                Disallow: {SiteAreas.Confirm}/
                Sitemap: {Root(http)}{SiteAreas.Sitemap}

                """;
            http.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Text(robots, "text/plain; charset=utf-8");
        }).CacheOutput(SiteOutputCache.PolicyName);

        return endpoints;
    }

    private static string Root(HttpContext http) => $"{http.Request.Scheme}://{http.Request.Host}";
}
