using EllieAppointment.Domain.Branding;

namespace EllieAppointment.Domain.Tests.Branding;

public sealed class ClientThemeTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_theme_takes_its_design_s_colors()
    {
        var theme = new ClientTheme(SiteDesign.Elegant, _now);

        theme.Design.Should().Be(SiteDesign.Elegant);
        theme.Colors.Should().Be(ThemeColors.DefaultsFor(SiteDesign.Elegant));
    }

    [Fact]
    public void Switching_the_design_keeps_the_branding()
    {
        var theme = new ClientTheme(SiteDesign.Fresh, _now);
        var colors = new ThemeColors(HexColor.Parse("#1d4ed8"), HexColor.Parse("#ffffff"), HexColor.Parse("#111111"));
        theme.SetColors(colors);
        theme.SetTexts(new ThemeTexts("Hello", "Welcome", null, "About"));
        theme.SetImage(BrandingImage.Logo, "client/branding/logo.png");

        theme.ChangeDesign(SiteDesign.Bold);

        theme.Design.Should().Be(SiteDesign.Bold);
        theme.Colors.Should().Be(colors);
        theme.HeroHeading.Should().Be("Hello");
        theme.LogoKey.Should().Be("client/branding/logo.png");
    }

    [Fact]
    public void Unreadable_colors_cannot_be_set()
    {
        var theme = new ClientTheme(SiteDesign.Fresh, _now);

        var act = () => theme.SetColors(new ThemeColors(HexColor.Parse("#0f766e"), HexColor.White, HexColor.Parse("#eeeeee")));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Empty_text_falls_back_to_the_default_wording()
    {
        var theme = new ClientTheme(SiteDesign.Fresh, _now);

        theme.SetTexts(new ThemeTexts("  Hello  ", " ", null, ""));

        theme.Texts.Should().Be(new ThemeTexts("Hello", null, null, null));
    }

    [Fact]
    public void Text_longer_than_the_limits_is_refused()
    {
        ClientTheme.IsValidTexts(new ThemeTexts(new string('a', ThemeTexts.MaxHeadingLength), null, null, new string('a', ThemeTexts.MaxAboutTextLength))).Should().BeTrue();
        ClientTheme.IsValidTexts(new ThemeTexts(new string('a', ThemeTexts.MaxHeadingLength + 1), null, null, null)).Should().BeFalse();
        ClientTheme.IsValidTexts(new ThemeTexts(null, new string('a', ThemeTexts.MaxHeroTextLength + 1), null, null)).Should().BeFalse();
        ClientTheme.IsValidTexts(new ThemeTexts(null, null, null, new string('a', ThemeTexts.MaxAboutTextLength + 1))).Should().BeFalse();
    }

    [Theory]
    [InlineData("https://facebook.com/bellasalon", true)]
    [InlineData("https://www.instagram.com/bella.salon/", true)]
    [InlineData("http://facebook.com/bellasalon", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("facebook.com/bellasalon", false)]
    [InlineData("file:///etc/passwd", false)]
    public void Social_links_must_be_https_addresses(string url, bool valid) =>
        ClientTheme.IsValidContact(new ThemeContact(null, null, url, null)).Should().Be(valid);

    [Fact]
    public void Replacing_a_picture_returns_the_old_file_to_delete()
    {
        var theme = new ClientTheme(SiteDesign.Fresh, _now);

        theme.SetImage(BrandingImage.Hero, "a").Should().BeNull();
        theme.SetImage(BrandingImage.Hero, "b").Should().Be("a");
        theme.SetImage(BrandingImage.Hero, "b").Should().BeNull();
        theme.SetImage(BrandingImage.Hero, null).Should().Be("b");
        theme.HeroImageKey.Should().BeNull();
    }

    [Fact]
    public void The_default_theme_belongs_to_the_client_and_uses_the_first_design()
    {
        var clientId = Guid.NewGuid();

        var theme = ClientTheme.Default(clientId);

        theme.ClientId.Should().Be(clientId);
        theme.Design.Should().Be(SiteDesign.Fresh);
    }
}
