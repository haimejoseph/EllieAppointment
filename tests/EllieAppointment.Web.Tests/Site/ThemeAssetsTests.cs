using System.Net;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branding;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>Each client's site in its own design, colors, text, and pictures, over HTTP.</summary>
public sealed class ThemeAssetsTests(WebAppFactory app)
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9, 9];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_site_uses_its_own_design_and_colors()
    {
        var bold = await TestClients.CreateAsync(app, "Sharp Cuts", verified: true, _cancellationToken);
        var plain = await TestClients.CreateAsync(app, "Plain Nails", verified: true, _cancellationToken);
        await SaveThemeAsync(bold.Client.Id, theme =>
        {
            theme.ChangeDesign(SiteDesign.Bold);
            theme.SetColors(new ThemeColors(HexColor.Parse("#123456"), HexColor.White, HexColor.Black));
        });
        using var boldSite = app.CreateClientFor(bold.Hostname);
        using var plainSite = app.CreateClientFor(plain.Hostname);

        var boldPage = await boldSite.GetStringAsync("/", _cancellationToken);
        var plainPage = await plainSite.GetStringAsync("/", _cancellationToken);
        var boldCss = await boldSite.GetAsync("/theme/theme.css", _cancellationToken);
        var plainCss = await plainSite.GetStringAsync("/theme/theme.css", _cancellationToken);

        boldPage.Should().Contain("data-layout=\"bold\"").And.MatchRegex("href=\"/theme/theme\\.css\\?v=\\d+\"");
        plainPage.Should().Contain("data-layout=\"fresh\"");
        boldCss.Content.Headers.ContentType!.MediaType.Should().Be("text/css");
        boldCss.Headers.CacheControl!.Public.Should().BeTrue();
        (await boldCss.Content.ReadAsStringAsync(_cancellationToken)).Should().Contain("--site-color-primary: #123456;");
        plainCss.Should().Contain($"--site-color-primary: {ThemeColors.DefaultsFor(SiteDesign.Fresh).Primary};").And.NotContain("#123456");
    }

    [Fact]
    public async Task The_theme_stylesheet_and_pictures_exist_only_on_a_client_s_site()
    {
        using var admin = app.CreateClientFor("admin.localhost");

        (await admin.GetAsync("/theme/theme.css", _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.GetAsync("/theme/logo", _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_picture_is_served_only_on_its_own_client_s_site()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var other = await TestClients.CreateAsync(app, "Other Salon", verified: true, _cancellationToken);
        string key;
        using (var content = new MemoryStream(_png))
        {
            key = await app.Services.GetRequiredService<IFileStorage>().SaveAsync(bella.Client.Id, "branding", ".png", content, _cancellationToken);
        }

        await SaveThemeAsync(bella.Client.Id, theme => theme.SetImage(BrandingImage.Logo, key));
        using var bellaSite = app.CreateClientFor(bella.Hostname);
        using var otherSite = app.CreateClientFor(other.Hostname);

        var logo = await bellaSite.GetAsync("/theme/logo", _cancellationToken);
        var page = await bellaSite.GetStringAsync("/", _cancellationToken);

        logo.StatusCode.Should().Be(HttpStatusCode.OK);
        logo.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        logo.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        (await logo.Content.ReadAsByteArrayAsync(_cancellationToken)).Should().Equal(_png);
        page.Should().MatchRegex("<img class=\"site-logo\" src=\"/theme/logo\\?v=\\d+\" alt=\"Bella Salon\"");
        (await bellaSite.GetAsync("/theme/hero", _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bellaSite.GetAsync("/theme/other", _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otherSite.GetAsync("/theme/logo", _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_site_s_own_text_is_shown_as_plain_text()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        await SaveThemeAsync(bella.Client.Id, theme =>
        {
            theme.SetTexts(new ThemeTexts("Look your best", "Two branches in Quezon City.", "Since 2015", "<script>alert(1)</script>\nSecond line"));
            theme.SetContact(new ThemeContact("0917 555 0100", "hello@bella.example", "https://facebook.com/bella", null));
        });
        using var site = app.CreateClientFor(bella.Hostname);

        var page = await site.GetStringAsync("/", _cancellationToken);

        page.Should().Contain(">Look your best</h1>")
            .And.Contain("Two branches in Quezon City.")
            .And.Contain(">Since 2015</h2>")
            .And.Contain("&lt;script&gt;alert(1)&lt;/script&gt;").And.NotContain("<script>alert(1)")
            .And.Contain("href=\"tel:0917 555 0100\"")
            .And.Contain("href=\"https://facebook.com/bella\" rel=\"noopener noreferrer\"");
    }

    private async Task SaveThemeAsync(Guid clientId, Action<ClientTheme> change) =>
        (await app.Services.GetRequiredService<IClientAdministrationStore>().UpdateThemeAsync(clientId, theme =>
        {
            change(theme);
            return Result.Success;
        }, _cancellationToken)).Succeeded.Should().BeTrue();
}
