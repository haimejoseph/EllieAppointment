using System.Net;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Web.Branding;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Site;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.SuperAdmin;

/// <summary>
/// The super-admin's design editor and its preview, over HTTP. The editor's buttons call
/// <see cref="BrandingHandler"/>, which has its own tests.
/// </summary>
public sealed class DesignEditorTests(WebAppFactory app)
{
    private static readonly byte[] _jpeg = [0xFF, 0xD8, 0xFF, 0xDB, 7, 7, 7];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_super_admin_opens_the_design_editor_from_the_client_page()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        using var browser = await SuperAdminBrowserAsync();

        (await browser.GetPageAsync($"/super/clients/{client.Client.Id}")).Should().Contain($"href=\"/super/clients/{client.Client.Id}/design\"");
        (await browser.GetPageAsync($"/super/clients/{client.Client.Id}/design")).Should().Contain("Website design").And.Contain("Save and publish").And.Contain("Bold: dark bands");
    }

    [Fact]
    public async Task The_preview_shows_the_draft_with_the_client_s_real_services_and_the_live_site_stays_as_it_was()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var clientId = site.Test.Client.Id;
        var token = Previews.Start(clientId, Draft(SiteDesign.Elegant, "Unhurried care", new Dictionary<BrandingImage, DraftPicture>
        {
            [BrandingImage.Hero] = new(null, new PreparedImage(_jpeg, FileTypes.Jpeg)),
        }));
        using var browser = await SuperAdminBrowserAsync();
        var path = BrandingPreviewEndpoints.PagePath(clientId, token);

        var preview = await browser.GetAsync(path);
        var page = await preview.Content.ReadAsStringAsync(_cancellationToken);
        var css = await browser.GetPageAsync($"{path}/theme.css");
        var hero = await browser.GetAsync($"{path}/hero");

        preview.StatusCode.Should().Be(HttpStatusCode.OK);
        preview.Headers.CacheControl!.NoStore.Should().BeTrue();
        page.Should().Contain("data-layout=\"elegant\"").And.Contain(">Unhurried care</h1>").And.Contain("Haircut")
            .And.Contain($"href=\"{path}/theme.css?r=1\"").And.Contain($"src=\"{path}/hero?r=1\"")
            .And.Contain("The appointment pages look like this");
        css.Should().Contain("--site-color-primary: #7a3e65;");
        (await hero.Content.ReadAsByteArrayAsync(_cancellationToken)).Should().Equal(_jpeg);
        (await browser.GetAsync($"{path}/logo")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var live = app.CreateClientFor(site.Test.Hostname);
        var livePage = await live.GetStringAsync("/", _cancellationToken);
        livePage.Should().Contain("data-layout=\"fresh\"").And.NotContain("Unhurried care");
    }

    [Fact]
    public async Task A_draft_answers_only_for_its_own_client_and_token()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Salon", verified: true, _cancellationToken);
        var token = Previews.Start(bella.Client.Id, Draft(SiteDesign.Bold, "Bella's draft", new Dictionary<BrandingImage, DraftPicture>()));
        using var browser = await SuperAdminBrowserAsync();

        (await browser.GetAsync(BrandingPreviewEndpoints.PagePath(other.Client.Id, token))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync($"{BrandingPreviewEndpoints.PagePath(other.Client.Id, token)}/theme.css")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await browser.GetAsync(BrandingPreviewEndpoints.PagePath(bella.Client.Id, "0123456789abcdef0123456789abcdef"))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        Previews.End(bella.Client.Id, token);
        (await browser.GetAsync(BrandingPreviewEndpoints.PagePath(bella.Client.Id, token))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Client_admins_cannot_reach_the_design_editor_or_a_preview()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var token = Previews.Start(client.Client.Id, Draft(SiteDesign.Bold, "Draft", new Dictionary<BrandingImage, DraftPicture>()));
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);
        using var anonymous = new AdminBrowser(app);

        (await browser.RedirectOfAsync($"/super/clients/{client.Client.Id}/design")).Should().StartWith("/account/access-denied");
        (await browser.RedirectOfAsync(BrandingPreviewEndpoints.PagePath(client.Client.Id, token))).Should().StartWith("/account/access-denied");
        (await anonymous.RedirectOfAsync(BrandingPreviewEndpoints.PagePath(client.Client.Id, token))).Should().StartWith("/super/login");
    }

    private BrandingPreviews Previews => app.Services.GetRequiredService<BrandingPreviews>();

    private static BrandingDraft Draft(SiteDesign design, string heading, IReadOnlyDictionary<BrandingImage, DraftPicture> pictures) =>
        new(design, ThemeColors.DefaultsFor(design), new ThemeTexts(heading, null, null, null), ThemeContact.None, pictures, 1);

    private async Task<AdminBrowser> SuperAdminBrowserAsync()
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);
        return browser;
    }
}
