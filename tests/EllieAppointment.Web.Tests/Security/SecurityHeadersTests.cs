using System.Net;
using System.Text.RegularExpressions;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Web.Security;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Site;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Net.Http.Headers;

namespace EllieAppointment.Web.Tests.Security;

public sealed partial class SecurityHeadersTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_clients_site_sends_the_browser_protections()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var client = app.CreateClientFor(site.Hostname);

        using var response = await client.GetAsync("/", _cancellationToken);

        ShouldHaveProtections(response);
    }

    [Fact]
    public async Task Refusals_and_missing_pages_send_them_too()
    {
        using var unknownHost = app.CreateClientFor("nobody.localhost");
        using var unknown = await unknownHost.GetAsync("/", _cancellationToken);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        ShouldHaveProtections(unknown);

        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var client = app.CreateClientFor(site.Hostname);
        using var missing = await client.GetAsync("/no-such-page", _cancellationToken);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        ShouldHaveProtections(missing);
    }

    [Fact]
    public void Scripts_may_come_only_from_the_app_or_carry_the_requests_nonce()
    {
        var policy = SecurityHeaders.ContentSecurityPolicy("abc", isHttps: false);

        policy.Should().Contain("script-src 'self' 'nonce-abc';")
            .And.Contain("frame-ancestors 'self'")
            .And.Contain("form-action 'self'")
            .And.Contain("object-src 'none'")
            .And.NotContain("unsafe-eval")
            .And.NotContain("upgrade-insecure-requests");
        Regex.Match(policy, "script-src[^;]*").Value.Should().NotContain("unsafe-inline");
        SecurityHeaders.ContentSecurityPolicy("abc", isHttps: true).Should().EndWith("upgrade-insecure-requests");
    }

    [Fact]
    public async Task Every_inline_script_on_the_site_carries_the_nonce_of_its_own_request()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var client = app.CreateClientFor(site.Hostname);

        string? firstNonce = null;
        foreach (var path in new[] { "/", "/appointment", $"/appointment/main/{site.ServiceId}", "/no-such-page" })
        {
            using var response = await client.GetAsync(path, _cancellationToken);
            var nonce = NonceOf(response);
            InlineScriptsShouldCarry(await response.Content.ReadAsStringAsync(_cancellationToken), nonce, path);
            nonce.Should().NotBe(firstNonce, "each request gets its own nonce");
            firstNonce ??= nonce;
        }
    }

    [Fact]
    public async Task Every_inline_script_in_the_admin_area_carries_the_nonce()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);

        using (var login = await browser.GetAsync("/admin/login"))
        {
            ShouldHaveProtections(login);
            InlineScriptsShouldCarry(await login.Content.ReadAsStringAsync(_cancellationToken), NonceOf(login), "/admin/login");
        }

        await browser.SignInAsync(owner);
        foreach (var path in new[] { "/admin", "/admin/calendar", "/admin/services" })
        {
            using var response = await browser.GetAsync(path);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            InlineScriptsShouldCarry(await response.Content.ReadAsStringAsync(_cancellationToken), NonceOf(response), path);
        }
    }

    [Fact]
    public async Task Cookies_are_http_only_and_same_site()
    {
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://admin.localhost") });

        using var response = await client.GetAsync("/admin/login", _cancellationToken);

        var cookies = response.Headers.GetValues(HeaderNames.SetCookie).ToList();
        cookies.Should().NotBeEmpty();
        cookies.Should().AllSatisfy(cookie => cookie.Should().Contain("httponly").And.MatchRegex("samesite=(lax|strict)"));
    }

    private static void ShouldHaveProtections(HttpResponseMessage response)
    {
        response.Headers.GetValues(HeaderNames.ContentSecurityPolicy).Single().Should().Contain("default-src 'self'");
        response.Headers.GetValues(HeaderNames.XContentTypeOptions).Single().Should().Be("nosniff");
        response.Headers.GetValues(HeaderNames.XFrameOptions).Single().Should().Be("SAMEORIGIN");
        response.Headers.GetValues("Referrer-Policy").Single().Should().Be("strict-origin-when-cross-origin");
        response.Headers.Contains("Permissions-Policy").Should().BeTrue();
    }

    private static string NonceOf(HttpResponseMessage response) =>
        PolicyNonce().Match(response.Headers.GetValues(HeaderNames.ContentSecurityPolicy).Single()).Groups[1].Value;

    /// <summary>JSON data blocks never run, so they need no nonce.</summary>
    private static void InlineScriptsShouldCarry(string html, string nonce, string path)
    {
        nonce.Should().NotBeEmpty();
        foreach (Match script in ScriptTag().Matches(html))
        {
            var attributes = script.Groups[1].Value;
            if (attributes.Contains("src=") || attributes.Contains("application/ld+json"))
            {
                continue;
            }

            attributes.Should().Contain($"nonce=\"{nonce}\"", $"the inline script on {path} must run under the policy");
        }
    }

    [GeneratedRegex("'nonce-([^']+)'")]
    private static partial Regex PolicyNonce();

    [GeneratedRegex("<script([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptTag();
}
