using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

public sealed class ErrorPagesTests(WebAppFactory app)
{
    private const string FailingPath = "/test-only/fail";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_missing_page_on_a_clients_site_is_shown_in_its_own_design()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var client = app.CreateClientFor(site.Hostname);

        using var response = await client.GetAsync("/no-such-page", _cancellationToken);
        var page = await response.Content.ReadAsStringAsync(_cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        page.Should().Contain("Page not found | Bella Salon")
            .And.Contain("class=\"site\"")
            .And.Contain("href=\"/appointment\"")
            .And.Contain("<meta name=\"robots\" content=\"noindex\"");
    }

    [Fact]
    public async Task A_missing_page_in_the_admin_area_is_plain_not_the_clients_site()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        using var response = await browser.GetAsync("/admin/no-such-page");
        var page = await response.Content.ReadAsStringAsync(_cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        page.Should().Contain("Page not found").And.Contain("class=\"plain").And.NotContain("class=\"site\"");
    }

    [Fact]
    public async Task An_unexpected_error_shows_a_friendly_page_without_details()
    {
        using var production = InProduction();
        using var client = production.CreateClientFor("admin.localhost");

        using var response = await client.GetAsync(FailingPath, _cancellationToken);
        var page = await response.Content.ReadAsStringAsync(_cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        page.Should().Contain("Something went wrong").And.Contain("reference")
            .And.NotContain("Secret detail").And.NotContain("InvalidOperationException").And.NotContain(" at ");
    }

    [Fact]
    public async Task A_missing_page_in_production_is_friendly_too()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var production = InProduction();
        using var client = production.CreateClientFor(site.Hostname);

        using var response = await client.GetAsync("/no-such-page", _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("Page not found | Bella Salon");
    }

    /// <summary>The app as deployed (no developer error page), with an address that always fails.</summary>
    private WebApplicationFactory<Program> InProduction() =>
        app.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Hosting:RootDomain"] = "localhost",
                ["Hosting:AdminHost"] = "admin.localhost",
                ["Hosting:AdminUrl"] = "http://admin.localhost",
                ["Email:Provider"] = "File",
                ["Email:From"] = "Test <no-reply@example.com>",
            }))
            .ConfigureTestServices(services => services.AddSingleton<IStartupFilter, FailingEndpoint>()));

    private sealed class FailingEndpoint : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => builder =>
        {
            next(builder);
            builder.Map(FailingPath, failing => failing.Run(_ => throw new InvalidOperationException("Secret detail")));
        };
    }
}
