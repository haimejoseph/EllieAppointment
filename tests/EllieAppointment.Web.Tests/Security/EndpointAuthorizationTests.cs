using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Security;

/// <summary>
/// Every address the app answers must either require a sign-in policy or be on the reviewed list of public addresses
/// below, with the reason it is public. A new endpoint fails this test until someone decides which it is.
/// </summary>
public sealed class EndpointAuthorizationTests(WebAppFactory app)
{
    /// <summary>Route pattern, and why anyone may open it. Each checks the client or a secret itself where it needs to.</summary>
    private static readonly Dictionary<string, string> _public = new()
    {
        ["/"] = "the product page, or a client's home page",
        ["/Error"] = "the error page",
        ["/not-found"] = "the missing-page page",
        ["/health"] = "uptime checks",
        ["/admin/login"] = "sign-in",
        ["/super/login"] = "sign-in",
        ["/account/access-denied"] = "tells a signed-in user they lack access",
        ["/account/forgot-password"] = "password reset request",
        ["/account/set-password"] = "password reset, checked by the emailed token",
        ["/account/accept-invite"] = "invite, checked by the emailed token",
        ["/account/two-factor"] = "second sign-in step, checked by Identity's two-factor cookie",
        ["/account/recovery-code"] = "second sign-in step, checked by Identity's two-factor cookie",
        ["/account/logout"] = "sign-out (a form post with the anti-forgery token)",
        ["/appointment"] = "public appointment pages, client sites only",
        ["/appointment/{BranchSlug}"] = "public appointment pages, client sites only",
        ["/appointment/{BranchSlug}/{ServiceId:guid}"] = "public appointment pages, client sites only",
        ["/appointment/{BranchSlug}/{ServiceId:guid}/{StaffKey}"] = "public appointment pages, client sites only",
        ["/appointment/{BranchSlug}/{ServiceId:guid}/{StaffKey}/details"] = "public appointment pages, client sites only",
        ["/confirm/{AppointmentId:guid}"] = "code entry, checked by the hashed code and attempt limits",
        ["/my-appointment/{Token}"] = "private manage link, checked by the hashed token",
        ["/my-appointment/{Token}/cancel"] = "private manage link, checked by the hashed token",
        ["/my-appointment/{Token}/change"] = "private manage link, checked by the hashed token",
        ["/posts"] = "published posts, client sites only",
        ["/posts/{Slug}"] = "published posts, client sites only",
        ["/sitemap.xml"] = "search engines, client sites only",
        ["/robots.txt"] = "search engines, client sites only",
        ["/privacy"] = "the site's privacy policy, client sites only",
        ["/terms"] = "the site's terms of use, client sites only",
        ["/theme/theme.css"] = "the site's colours, client sites only",
        ["/theme/{name}"] = "the site's logo and pictures, client sites only",
        ["/media/staff/{staffId:guid}"] = "staff photos of the request's own client",
        ["/media/posts/{imageId:guid}/{size}"] = "published post pictures of the site's own client; drafts only for its owner",
        ["/_blazor"] = "Blazor's connection; each page and component checks its own policy",
        ["/_blazor/negotiate"] = "Blazor's connection; each page and component checks its own policy",
        ["/_blazor/refresh"] = "Blazor's page refresh after reconnecting",
        ["/_blazor/disconnect"] = "Blazor's connection, closed by the browser",
        ["/_blazor/initializers"] = "Blazor's startup scripts",
        ["/_framework/opaque-redirect"] = "Blazor's redirects after a form post",
        ["/_framework/blazor.server.js"] = "Blazor's script",
        ["/_framework/blazor.web.js"] = "Blazor's script",
        ["/{**path:file}"] = "files under wwwroot only (stylesheets, scripts)",
    };

    /// <summary>Added by the .NET tooling in development only; not checked for staleness, because builds differ.</summary>
    private static readonly HashSet<string> _developmentTools = ["/_framework/dotnet-browser-tools/hot-reload-settings.json"];

    [Fact]
    public void Every_endpoint_requires_a_policy_or_is_reviewed_as_public()
    {
        var endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<StaticAssetDescriptor>() is null)
            .ToList();

        var unreviewed = endpoints
            .Where(endpoint => !RequiresPolicy(endpoint) && !_public.ContainsKey(Pattern(endpoint)) && !_developmentTools.Contains(Pattern(endpoint)))
            .Select(endpoint => $"{Pattern(endpoint)} ({endpoint.DisplayName})")
            .Distinct()
            .ToList();

        string.Join(", ", unreviewed).Should().BeEmpty("every endpoint must require a policy, or be added to the reviewed public list with its reason");
    }

    [Fact]
    public void The_public_list_has_no_stale_entries()
    {
        var patterns = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Select(Pattern).ToHashSet();

        _public.Keys.Where(pattern => !patterns.Contains(pattern)).Should().BeEmpty();
    }

    [Fact]
    public void Admin_and_super_admin_addresses_are_never_public()
    {
        _public.Keys.Where(pattern => pattern.StartsWith("/admin/", StringComparison.Ordinal) || pattern.StartsWith("/super/", StringComparison.Ordinal))
            .Should().BeEquivalentTo("/admin/login", "/super/login");
    }

    private static bool RequiresPolicy(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
        && endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0;

    private static string Pattern(RouteEndpoint endpoint) => "/" + endpoint.RoutePattern.RawText?.Trim('/');
}
