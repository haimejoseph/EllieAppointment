using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>What a client's site tells search engines and shared links: head tags and schema.org data.</summary>
public sealed partial class SiteSearchTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_home_page_describes_each_active_branch_as_a_local_business()
    {
        var site = await TestSites.CreateAsync(app, "Bella </script> Salon", _cancellationToken);
        await TestSites.AddBranchAsync(app, site, "Cebu Branch", "cebu", _cancellationToken);
        await SetDetailsAsync(site.Test.MainBranchId);
        using var browser = new AdminBrowser(app, site.Hostname);

        var page = await browser.GetPageAsync("/");

        var json = JsonLd().Match(page);
        json.Success.Should().BeTrue("the home page carries one JSON-LD block");
        json.Groups[1].Value.Should().NotContain("</script>", "the business name cannot end the script element");
        using var data = JsonDocument.Parse(json.Groups[1].Value);
        data.RootElement.GetProperty("@context").GetString().Should().Be("https://schema.org");
        var entries = data.RootElement.GetProperty("@graph").EnumerateArray().ToList();
        entries.Select(entry => entry.GetProperty("@type").GetString()).Should().Equal("LocalBusiness", "LocalBusiness");
        entries.Select(entry => entry.GetProperty("name").GetString()).Should().Equal("Bella </script> Salon - Cebu Branch", "Bella </script> Salon - Main");

        var main = entries[1];
        main.GetProperty("url").GetString().Should().Be($"http://{site.Hostname}/");
        main.GetProperty("telephone").GetString().Should().Be("02 8123 4567");
        main.GetProperty("email").GetString().Should().Be("main@example.com");
        var address = main.GetProperty("address");
        address.GetProperty("streetAddress").GetString().Should().Be("1 Ayala Ave");
        address.GetProperty("addressLocality").GetString().Should().Be("Makati");
        address.GetProperty("addressRegion").GetString().Should().Be("Metro Manila");
        address.GetProperty("postalCode").GetString().Should().Be("1226");
        var hours = main.GetProperty("openingHoursSpecification").EnumerateArray().ToList();
        hours.Should().HaveCount(7);
        hours[0].GetProperty("dayOfWeek").GetString().Should().Be("https://schema.org/Monday");
        hours[0].GetProperty("opens").GetString().Should().Be("08:00");
        hours[0].GetProperty("closes").GetString().Should().Be("20:00");
        entries[0].TryGetProperty("address", out _).Should().BeFalse("a branch without an address has none");
    }

    [Fact]
    public async Task The_home_page_has_a_description_a_canonical_address_and_shared_link_tags()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var home = $"http://{site.Hostname}/";

        var page = WebUtility.HtmlDecode(await browser.GetPageAsync("/"));

        page.Should().Contain("<meta name=\"description\" content=\"Make an appointment with Bella Salon online.\"")
            .And.Contain($"<link rel=\"canonical\" href=\"{home}\"")
            .And.Contain("<meta property=\"og:type\" content=\"website\"")
            .And.Contain("<meta property=\"og:title\" content=\"Bella Salon\"")
            .And.Contain($"<meta property=\"og:url\" content=\"{home}\"")
            .And.NotContain("og:image", "the client has no pictures");
    }

    [Fact]
    public async Task The_details_step_is_kept_out_of_search_results()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var details = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];

        (await browser.GetPageAsync(details)).Should().Contain("<meta name=\"robots\" content=\"noindex\"");
    }

    private async Task SetDetailsAsync(Guid branchId)
    {
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        var branch = await context.Branches.SingleAsync(candidate => candidate.Id == branchId, _cancellationToken);
        branch.SetAddress("1 Ayala Ave", "Makati", "Metro Manila", "1226");
        branch.SetContact("02 8123 4567", "main@example.com");
        await context.SaveChangesAsync(_cancellationToken);
    }

    [GeneratedRegex("<script type=\"application/ld\\+json\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLd();
}
