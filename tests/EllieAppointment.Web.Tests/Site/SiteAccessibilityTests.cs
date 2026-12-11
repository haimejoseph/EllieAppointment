using System.Text.RegularExpressions;
using EllieAppointment.Web.Tests.Accounts;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>
/// Basic accessibility of every public page of a client's site, read from the HTML: a language, a title, one main
/// heading, a skip link to the main content, text for every picture, and no repeated element IDs.
/// </summary>
public sealed partial class SiteAccessibilityTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_public_page_has_a_title_one_main_heading_a_skip_link_and_picture_text()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await TestPosts.SwitchAsync(app, site.Test.Client.Id, on: true, _cancellationToken);
        var post = await TestPosts.AddAsync(app, site.Test.Client.Id, "Holiday hours", "We are **open**.", published: true, _cancellationToken, withPicture: true);
        using var browser = new AdminBrowser(app, site.Hostname);
        var times = TestSites.TimesPath(site, site.AnaId);
        var details = TestSites.DetailsLinks(await browser.GetPageAsync(times))[0];

        string[] paths =
        [
            "/", "/appointment/main", $"/appointment/main/{site.ServiceId}", times, details,
            "/posts", $"/posts/{post.Slug}", "/privacy", "/terms", "/no-such-page",
        ];
        foreach (var path in paths)
        {
            using var response = await browser.GetAsync(path);
            var page = await response.Content.ReadAsStringAsync(_cancellationToken);

            page.Should().Contain("<html lang=\"en\"", path);
            Title().Match(page).Groups[1].Value.Trim().Should().NotBeEmpty(path);
            H1().Matches(page).Should().ContainSingle(path);
            page.Should().Contain("href=\"#main\"", path).And.Contain("id=\"main\"", path);
            Img().Matches(page).Should().OnlyContain(image => image.Value.Contains(" alt=", StringComparison.Ordinal), path);
            var ids = Id().Matches(page).Select(match => match.Groups[1].Value).ToList();
            ids.Should().OnlyHaveUniqueItems(path);
        }
    }

    [GeneratedRegex("<title>([^<]*)</title>")]
    private static partial Regex Title();

    [GeneratedRegex("<h1[ >]")]
    private static partial Regex H1();

    [GeneratedRegex("<img [^>]*>")]
    private static partial Regex Img();

    [GeneratedRegex("\\sid=\"([^\"]+)\"")]
    private static partial Regex Id();
}
