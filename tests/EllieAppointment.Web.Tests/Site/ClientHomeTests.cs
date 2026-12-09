using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>A client's home page and its contact form, over HTTP.</summary>
public sealed class ClientHomeTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_home_page_shows_the_services_and_branches_and_leads_to_an_appointment()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        await TestSites.AddBranchAsync(app, site, "Cebu Branch", "cebu", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);

        var page = WebUtility.HtmlDecode(await browser.GetPageAsync("/"));

        page.Should().Contain(">Bella Salon</h1>")
            .And.Contain("href=\"/appointment\"")
            .And.Contain("Haircut").And.Contain("PHP 350")
            .And.Contain("Our branches").And.Contain("Cebu Branch").And.Contain("href=\"/appointment/cebu\"")
            .And.Contain("Send us a message").And.Contain("Choose a branch")
            .And.Contain("<meta name=\"description\"").And.Contain("/theme/theme.css");
    }

    [Fact]
    public async Task Without_bookable_services_the_home_page_says_appointments_are_not_open_yet()
    {
        var test = await TestClients.CreateAsync(app, "New Spa", verified: true, _cancellationToken);
        using var browser = new AdminBrowser(app, test.Hostname);

        (await browser.GetPageAsync("/")).Should().Contain("Online appointments are not open yet").And.NotContain("Choose a branch", "one branch needs no choice");
    }

    [Fact]
    public async Task A_message_is_kept_for_the_chosen_branch_and_emailed_to_its_manager()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var cebu = await TestSites.AddBranchAsync(app, site, "Cebu Branch", "cebu", _cancellationToken);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, site.Test.Client.Id, withAuthenticator: false, _cancellationToken);
        var manager = await TestAccounts.CreateAsync(app, AccountKind.BranchManager, site.Test.Client.Id, withAuthenticator: false, _cancellationToken);
        await AssignAsync(site.Test.Client.Id, manager.Id, cebu);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = $"v{Guid.NewGuid():N}@example.com";

        var next = await browser.SubmitForRedirectAsync("/", "contact", new Dictionary<string, string>
        {
            ["Input.Name"] = "Maria Clara",
            ["Input.Email"] = email,
            ["Input.BranchId"] = cebu.ToString(),
            ["Input.Message"] = "Do you open on holidays?",
            ["Input.AcceptPrivacy"] = "true",
        });

        next.Should().Be("/?sent=1", "the redirect ends with #contact, which the test browser leaves out");
        (await browser.GetPageAsync("/?sent=1")).Should().Contain("Your message was sent");
        app.Emails.To(manager.Email).Should().ContainSingle(message => message.Subject == "New message from Maria Clara" && message.ReplyTo == email);
        app.Emails.To(owner.Email).Should().BeEmpty("the branch has a manager");
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        (await context.Inquiries.SingleAsync(inquiry => inquiry.Email == email, _cancellationToken)).BranchId.Should().Be(cebu);
    }

    [Fact]
    public async Task A_message_without_the_privacy_consent_is_refused_and_nothing_is_sent()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = $"v{Guid.NewGuid():N}@example.com";

        var page = await browser.SubmitForPageAsync("/", "contact", new Dictionary<string, string>
        {
            ["Input.Name"] = "Maria Clara",
            ["Input.Email"] = email,
            ["Input.Message"] = "Hello",
        });

        page.Should().Contain("Please agree to the privacy notice").And.Contain("Maria Clara", "what they typed is kept in the form");
        app.Emails.Sent.Should().NotContain(message => message.ReplyTo == email);
    }

    [Fact]
    public async Task A_filled_in_hidden_field_looks_sent_but_sends_nothing()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);
        var email = $"v{Guid.NewGuid():N}@example.com";

        var next = await browser.SubmitForRedirectAsync("/", "contact", new Dictionary<string, string>
        {
            ["Input.Name"] = "Spam Bot",
            ["Input.Email"] = email,
            ["Input.Message"] = "Buy now",
            ["Input.AcceptPrivacy"] = "true",
            ["Input.Website"] = "https://spam.example",
        });

        next.Should().Be("/?sent=1", "the redirect ends with #contact, which the test browser leaves out");
        app.Emails.Sent.Should().NotContain(message => message.ReplyTo == email);
    }

    private async Task AssignAsync(Guid clientId, Guid userId, Guid branchId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<Web.Clients.ClientContext>().Initialize(
            Application.Hosting.HostResolution.ForClient(clientId), Clients.SignedIn.Anonymous);
        await scope.ServiceProvider.GetRequiredService<Application.ClientAdmin.IBranchStore>().SetManagerBranchesAsync(userId, [branchId], _cancellationToken);
    }
}
