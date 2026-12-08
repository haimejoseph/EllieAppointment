using EllieAppointment.Domain.Branding;

namespace EllieAppointment.Domain.Tests.Branding;

public sealed class ThemeColorsTests
{
    [Theory]
    [InlineData("#0f766e", "#0f766e")]
    [InlineData("0F766E", "#0f766e")]
    [InlineData(" #abc ", "#aabbcc")]
    public void Colors_are_read_from_hex(string text, string expected)
    {
        HexColor.TryParse(text, out var color).Should().BeTrue();
        color.ToString().Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    [InlineData("red")]
    [InlineData("#0f766e; background: url(x)")]
    public void Anything_but_a_hex_color_is_refused(string? text) => HexColor.TryParse(text, out _).Should().BeFalse();

    [Fact]
    public void Contrast_follows_WCAG()
    {
        HexColor.Black.ContrastWith(HexColor.White).Should().BeApproximately(21, 0.01);
        HexColor.White.ContrastWith(HexColor.White).Should().BeApproximately(1, 0.01);
        HexColor.Parse("#767676").ContrastWith(HexColor.White).Should().BeApproximately(4.54, 0.01);
    }

    [Theory]
    [InlineData(SiteDesign.Fresh)]
    [InlineData(SiteDesign.Bold)]
    [InlineData(SiteDesign.Elegant)]
    public void Each_design_starts_with_readable_colors(SiteDesign design) =>
        ThemeColors.DefaultsFor(design).FindReadabilityProblem().Should().BeNull();

    [Theory]
    [InlineData("#777777", "#ffffff")]
    [InlineData("#ffff00", "#ffffff")]
    [InlineData("#333333", "#222222")]
    public void Unreadable_text_on_the_background_is_refused(string text, string background)
    {
        var colors = new ThemeColors(HexColor.Parse("#0f766e"), HexColor.Parse(background), HexColor.Parse(text));

        colors.FindReadabilityProblem().Should().Contain("hard to read").And.Contain(":1");
    }

    [Fact]
    public void Light_text_on_a_dark_background_is_fine() =>
        new ThemeColors(HexColor.Parse("#f5b700"), HexColor.Parse("#121212"), HexColor.Parse("#f2f2f2")).FindReadabilityProblem().Should().BeNull();

    [Fact]
    public void Every_derived_text_color_is_readable_whatever_the_brand_color()
    {
        var random = new Random(8);
        for (var i = 0; i < 2000; i++)
        {
            var colors = new ThemeColors(RandomColor(random), RandomColor(random), RandomColor(random));
            if (colors.FindReadabilityProblem() is not null)
            {
                continue;
            }

            var palette = ThemePalette.From(colors);
            foreach (var (name, foreground, background) in palette.TextPairs())
            {
                foreground.ContrastWith(background).Should().BeGreaterThanOrEqualTo(ThemeColors.MinTextContrast, $"{name} for {colors}");
            }

            palette.PrimaryEdge.ContrastWith(colors.Background).Should().BeGreaterThanOrEqualTo(3, $"buttons stand out for {colors}");
            palette.FieldBorder.ContrastWith(colors.Background).Should().BeGreaterThanOrEqualTo(3, $"form fields stand out for {colors}");
        }
    }

    [Fact]
    public void A_faint_brand_color_keeps_its_buttons_but_links_and_outlines_get_darker()
    {
        var bold = ThemePalette.From(ThemeColors.DefaultsFor(SiteDesign.Bold));

        bold.Primary.Should().Be(HexColor.Parse("#f5b700"));
        bold.OnPrimary.Should().Be(HexColor.Black);
        bold.PrimaryEdge.Should().Be(HexColor.Parse("#141414"));
        bold.Link.Should().NotBe(bold.Primary);
    }

    [Fact]
    public void A_strong_brand_color_is_used_as_it_is()
    {
        var fresh = ThemePalette.From(ThemeColors.DefaultsFor(SiteDesign.Fresh));

        fresh.Link.Should().Be(fresh.Primary);
        fresh.PrimaryEdge.Should().Be(fresh.Primary);
        fresh.OnPrimary.Should().Be(HexColor.White);
    }

    private static HexColor RandomColor(Random random) => new((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
}
