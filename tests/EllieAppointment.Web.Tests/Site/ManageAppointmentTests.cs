using System.Net;
using System.Text.RegularExpressions;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Web.Tests.Accounts;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>The customer's own changes through the private link, as a browser without script uses them.</summary>
public sealed partial class ManageAppointmentTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_customer_moves_their_appointment_to_another_free_time()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: false, _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var manage = (await ConfirmAsync(browser, site, email)).Split('?')[0];

        (await browser.GetPageAsync(manage)).Should().Contain("Change the time").And.Contain("Cancel the appointment").And.Contain("You can change the time or cancel online until")
            .And.Contain("<meta name=\"robots\" content=\"noindex\"", "a private link stays out of search engines")
            .And.Contain("<meta name=\"referrer\" content=\"no-referrer\"")
            .And.Contain("/theme/theme.css");
        var calendar = await browser.GetPageAsync($"{manage}/change?month={DateTimeOffset.UtcNow.AddMonths(1):yyyy-MM}");
        var times = ChangeLinks().Matches(calendar).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)).ToList();
        times.Should().HaveCountGreaterThan(1);
        (await browser.GetPageAsync(times[1])).Should().Contain("Change to this time").And.Contain("New time");

        var done = await browser.SubmitForRedirectAsync(times[1], "move", new Dictionary<string, string>());

        done.Should().Be($"{manage}?done=moved");
        (await browser.GetPageAsync(done)).Should().Contain("Your appointment is changed");
        app.Emails.To(email).Should().ContainSingle(message => message.Subject.StartsWith("Changed: Haircut"));
        app.Emails.To(owner.Email).Should().ContainSingle(message => message.Subject.StartsWith("Changed: Haircut now on"));
    }

    [Fact]
    public async Task A_customer_cancels_their_appointment_after_confirming()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var manage = (await ConfirmAsync(browser, site, email)).Split('?')[0];
        (await browser.GetPageAsync($"{manage}/cancel")).Should().Contain("Cancel the appointment?").And.Contain("Yes, cancel it");

        var done = await browser.SubmitForRedirectAsync($"{manage}/cancel", "cancel", new Dictionary<string, string>());

        done.Should().Be($"{manage}?done=cancelled");
        (await browser.GetPageAsync(done)).Should().Contain("Your appointment is cancelled").And.Contain("Cancelled").And.NotContain("Change the time");
        app.Emails.To(email).Should().ContainSingle(message => message.Subject.StartsWith("Cancelled: Haircut"));
        (await browser.GetPageAsync($"{manage}/cancel")).Should().Contain("can no longer be changed").And.NotContain("Yes, cancel it");
    }

    [Fact]
    public async Task An_unknown_link_is_not_found()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);

        using var change = await browser.GetAsync("/my-appointment/not-a-token/change");
        using var cancel = await browser.GetAsync("/my-appointment/not-a-token/cancel");

        change.StatusCode.Should().Be(HttpStatusCode.NotFound);
        cancel.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static string NewEmail() => $"c{Guid.NewGuid():N}@example.com";

    private async Task<string> ConfirmAsync(AdminBrowser browser, TestSite site, string email)
    {
        var detailsPath = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];
        var confirmPath = await browser.SubmitForRedirectAsync(detailsPath, "appointment-details", TestSites.Details(email));
        return await browser.SubmitForRedirectAsync(confirmPath, "code", new Dictionary<string, string> { ["Input.Code"] = TestSites.CodeFor(app.Emails, email) });
    }

    [GeneratedRegex(@"href=""(/my-appointment/[^""]+/change\?time=[^""]+)""")]
    private static partial Regex ChangeLinks();
}
