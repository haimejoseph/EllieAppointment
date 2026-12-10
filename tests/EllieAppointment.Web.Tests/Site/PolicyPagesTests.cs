using System.Net;
using EllieAppointment.Web.Tests.Accounts;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>The privacy policy and terms on a client's site.</summary>
public sealed class PolicyPagesTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_privacy_policy_names_the_business_the_kept_periods_and_how_to_reach_it()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);

        var page = WebUtility.HtmlDecode(await browser.GetPageAsync("/privacy"));

        page.Should().Contain("<title>Privacy policy | Bella Salon</title>")
            .And.Contain("<h1>Privacy policy</h1>")
            .And.Contain("Data Privacy Act of 2012")
            .And.Contain("deleted after 12 months")
            .And.Contain("kept for 90 days and then deleted")
            .And.Contain("National Privacy Commission")
            .And.Contain("href=\"/#contact\"")
            .And.Contain("href=\"/terms\"");
    }

    [Fact]
    public async Task The_terms_name_the_business()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);

        var page = WebUtility.HtmlDecode(await browser.GetPageAsync("/terms"));

        page.Should().Contain("<title>Terms of use | Bella Salon</title>")
            .And.Contain("provided by Bella Salon")
            .And.Contain("laws of the Philippines")
            .And.Contain("href=\"/privacy\"");
    }

    [Fact]
    public async Task Every_site_page_links_to_both_and_the_privacy_notice_to_the_policy()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);

        var home = await browser.GetPageAsync("/");

        home.Should().Contain("<a href=\"/privacy\">Privacy policy</a>").And.Contain("<a href=\"/terms\">Terms of use</a>");
        home.Should().Contain("Read the full privacy policy");
    }

    [Theory]
    [InlineData("/privacy")]
    [InlineData("/terms")]
    public async Task They_are_not_on_the_admin_address(string path)
    {
        using var client = app.CreateClientFor("admin.localhost");

        var response = await client.GetAsync(path, _cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
