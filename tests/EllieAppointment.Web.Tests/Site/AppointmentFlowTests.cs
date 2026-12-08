using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>
/// The public appointment pages over HTTP, as a browser without script uses them: plain links between the steps and
/// server-rendered forms for the details and the code.
/// </summary>
public sealed class AppointmentFlowTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_customer_makes_an_appointment_from_the_first_step_to_the_private_link()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: false, _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();

        (await browser.RedirectOfAsync("/appointment")).Should().Be("/appointment/main", "the branch step is skipped with one branch");
        (await browser.GetPageAsync("/appointment/main")).Should().Contain("Haircut").And.Contain("Step 1 of 5");
        (await browser.GetPageAsync($"/appointment/main/{site.ServiceId}")).Should()
            .Contain("Any available").And.Contain("Ana Santos").And.Contain("Ben Cruz").And.NotContain("Carl Reyes");

        var times = await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId));
        var detailsPath = TestSites.DetailsLinks(times).Should().NotBeEmpty().And.Subject.First();
        (await browser.GetPageAsync(detailsPath)).Should().Contain("Your details").And.Contain("Ana Santos");

        var confirmPath = await browser.SubmitForRedirectAsync(detailsPath, "appointment-details", TestSites.Details(email));
        confirmPath.Should().StartWith("/confirm/");
        (await browser.GetPageAsync(confirmPath)).Should().Contain("Enter your code").And.NotContain(email, "anyone with the address may open it");

        var manage = await browser.SubmitForRedirectAsync(confirmPath, "code", new Dictionary<string, string> { ["Input.Code"] = TestSites.CodeFor(app.Emails, email) });
        manage.Should().StartWith("/my-appointment/").And.Contain("new=1");

        var page = WebUtility.HtmlDecode(await browser.GetPageAsync(manage));
        page.Should().Contain("Your appointment is confirmed").And.Contain("Ana Santos").And.Contain("Juan dela Cruz").And.Contain("PHP 350");
        app.Emails.To(email).Should().Contain(message => message.Subject.StartsWith("Confirmed: Haircut"));
        app.Emails.LastLinkTo(email).Should().Be(manage.Split('?')[0], "the confirmation email links to the same private page");
        app.Emails.To(owner.Email).Should().ContainSingle(message => message.Subject.StartsWith("New appointment: Haircut"));
    }

    [Fact]
    public async Task The_private_page_is_kept_out_of_caches_and_other_sites_referrers()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var manage = await ConfirmAsync(browser, site, site.AnaId, NewEmail());

        using var response = await browser.GetAsync(manage);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
    }

    [Fact]
    public async Task A_wrong_code_is_refused_and_the_right_one_still_works()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var confirmPath = await HoldFirstTimeAsync(browser, site, site.AnaId, email);
        var code = TestSites.CodeFor(app.Emails, email);
        var wrong = code == "000000" ? "111111" : "000000";

        var page = await browser.SubmitForPageAsync(confirmPath, "code", new Dictionary<string, string> { ["Input.Code"] = wrong });

        page.Should().Contain("Enter your code").And.Contain("site-alert-error");
        (await browser.SubmitForRedirectAsync(confirmPath, "code", new Dictionary<string, string> { ["Input.Code"] = code }))
            .Should().StartWith("/my-appointment/");
    }

    [Fact]
    public async Task A_new_code_is_refused_right_after_the_last_one()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var confirmPath = await HoldFirstTimeAsync(browser, site, site.AnaId, email);

        (await browser.SubmitForPageAsync(confirmPath, "resend", new Dictionary<string, string>())).Should().Contain("Please wait a minute");

        app.Emails.To(email).Should().ContainSingle(message => message.Subject.Contains("is your code"));
    }

    [Fact]
    public async Task A_held_time_disappears_from_the_staff_members_times_but_not_from_anyone_elses()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var first = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];
        var time = first[first.IndexOf("?time=", StringComparison.Ordinal)..];

        await browser.SubmitForRedirectAsync(first, "appointment-details", TestSites.Details(NewEmail()));

        TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId))).Should().NotContain(link => link.EndsWith(time));
        TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.BenId))).Should().Contain(link => link.EndsWith(time));
        TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, null))).Should().Contain(link => link.EndsWith(time), "Ben is still free");
    }

    [Fact]
    public async Task A_time_taken_after_the_form_opened_shows_a_friendly_message_and_keeps_the_request()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var first = new AdminBrowser(app, site.Hostname);
        using var second = new AdminBrowser(app, site.Hostname);
        var detailsPath = TestSites.DetailsLinks(await first.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];
        var secondForm = await second.GetPageAsync(detailsPath);
        secondForm.Should().Contain("Send me a code");

        await first.SubmitForRedirectAsync(detailsPath, "appointment-details", TestSites.Details(NewEmail()));
        using var response = await second.SubmitLoadedAsync(detailsPath, "appointment-details", TestSites.Details(NewEmail(), "Maria Clara"), secondForm);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("that time was just taken").And.Contain("Choose another time");
        (await InquiryNamesAsync(site)).Should().Contain("Maria Clara", "the details are kept for follow-up");
    }

    [Fact]
    public async Task The_details_form_says_when_the_time_is_no_longer_free()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var detailsPath = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];
        await browser.SubmitForRedirectAsync(detailsPath, "appointment-details", TestSites.Details(NewEmail()));

        (await browser.GetPageAsync(detailsPath)).Should().Contain("no longer free").And.NotContain("Send me a code");
    }

    [Fact]
    public async Task Tampered_addresses_are_not_found()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var other = await TestSites.CreateAsync(app, "Other Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var detailsPath = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];

        string[] paths =
        [
            "/appointment/nowhere",
            $"/appointment/main/{Guid.NewGuid()}",
            $"/appointment/main/{other.ServiceId}",
            TestSites.TimesPath(site, site.CarlId),
            TestSites.TimesPath(site, other.AnaId),
            detailsPath.Replace(site.AnaId.ToString(), site.CarlId.ToString(), StringComparison.Ordinal),
            detailsPath.Replace("?time=", "?time=bad", StringComparison.Ordinal),
            $"/confirm/{Guid.NewGuid()}",
            "/my-appointment/not-a-token",
        ];
        foreach (var path in paths)
        {
            using var response = await browser.GetAsync(path);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, path);
        }
    }

    [Fact]
    public async Task A_time_outside_the_free_times_cannot_be_held()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var nightTime = $"{DateTimeOffset.UtcNow.AddMonths(1):yyyy-MM}-10T22:00";
        var pastTime = $"{DateTimeOffset.UtcNow.AddDays(-2):yyyy-MM-dd}T10:00";

        foreach (var time in new[] { nightTime, pastTime })
        {
            var path = $"/appointment/main/{site.ServiceId}/{site.AnaId}/details?time={time}";
            (await browser.GetPageAsync(path)).Should().Contain("no longer free").And.NotContain("Send me a code");
        }

        app.Emails.To(email).Should().BeEmpty();
    }

    [Fact]
    public async Task One_clients_links_do_not_work_on_another_clients_site()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var other = await TestSites.CreateAsync(app, "Other Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var confirmPath = await HoldFirstTimeAsync(browser, site, site.AnaId, email);
        var manage = await browser.SubmitForRedirectAsync(confirmPath, "code", new Dictionary<string, string> { ["Input.Code"] = TestSites.CodeFor(app.Emails, email) });
        using var elsewhere = new AdminBrowser(app, other.Hostname);

        foreach (var path in new[] { confirmPath, manage })
        {
            using var response = await elsewhere.GetAsync(path);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, path);
        }
    }

    [Fact]
    public async Task The_appointment_pages_exist_only_on_a_clients_site()
    {
        foreach (var host in new[] { "admin.localhost", "localhost" })
        {
            using var browser = new AdminBrowser(app, host);
            using var response = await browser.GetAsync("/appointment");
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, host);
        }
    }

    [Fact]
    public async Task A_suspended_clients_site_takes_no_appointments_even_from_a_form_opened_before()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var detailsPath = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];
        var form = await browser.GetPageAsync(detailsPath);

        await TestAccounts.SetClientStatusAsync(app, site.Test.Client.Id, "Suspended", _cancellationToken);
        using var posted = await browser.SubmitLoadedAsync(detailsPath, "appointment-details", TestSites.Details(email), form);
        using var opened = await browser.GetAsync("/appointment");

        posted.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        opened.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        app.Emails.To(email).Should().BeEmpty();
    }

    [Fact]
    public async Task With_several_branches_the_customer_chooses_one_first()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await TestSites.AddBranchAsync(app, site, "Cebu Branch", "cebu", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);

        var branches = await browser.GetPageAsync("/appointment");
        branches.Should().Contain("Choose a branch").And.Contain("href=\"/appointment/cebu\"").And.Contain("href=\"/appointment/main\"");

        (await browser.GetPageAsync($"/appointment/cebu/{site.ServiceId}")).Should()
            .Contain("Dina Lopez").And.NotContain("Ana Santos", "staff belong to one branch");
        TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, null, "cebu"))).Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_filled_in_hidden_field_sends_nothing()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = NewEmail();
        var detailsPath = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];
        var fields = TestSites.Details(email);
        fields["Input.Website"] = "https://spam.example";

        (await browser.SubmitForPageAsync(detailsPath, "appointment-details", fields)).Should().Contain("could not be sent");

        app.Emails.To(email).Should().BeEmpty();
    }

    [Fact]
    public async Task Form_posts_on_a_clients_site_are_rate_limited_per_address()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var limited = app.WithConfiguration(RateLimits.SiteFormPostsPerMinuteKey, "2");
        using var browser = new AdminBrowser(limited, site.Hostname);
        var detailsPath = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, site.AnaId)))[0];
        var invalid = new Dictionary<string, string> { ["Input.Name"] = "Juan" };

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var allowed = await browser.SubmitAsync(detailsPath, "appointment-details", invalid);
            allowed.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var refused = await browser.SubmitAsync(detailsPath, "appointment-details", invalid);
        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await browser.GetAsync(detailsPath)).StatusCode.Should().Be(HttpStatusCode.OK, "pages still open; only posts are limited");
    }

    private async Task<List<string>> InquiryNamesAsync(TestSite site)
    {
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        return await context.Inquiries.Where(inquiry => inquiry.ClientId == site.Test.Client.Id).Select(inquiry => inquiry.Name).ToListAsync(_cancellationToken);
    }

    private static string NewEmail() => $"c{Guid.NewGuid():N}@example.com";

    private static async Task<string> HoldFirstTimeAsync(AdminBrowser browser, TestSite site, Guid staffId, string email)
    {
        var detailsPath = TestSites.DetailsLinks(await browser.GetPageAsync(TestSites.TimesPath(site, staffId)))[0];
        return await browser.SubmitForRedirectAsync(detailsPath, "appointment-details", TestSites.Details(email));
    }

    private async Task<string> ConfirmAsync(AdminBrowser browser, TestSite site, Guid staffId, string email)
    {
        var confirmPath = await HoldFirstTimeAsync(browser, site, staffId, email);
        return await browser.SubmitForRedirectAsync(confirmPath, "code", new Dictionary<string, string> { ["Input.Code"] = TestSites.CodeFor(app.Emails, email) });
    }
}
