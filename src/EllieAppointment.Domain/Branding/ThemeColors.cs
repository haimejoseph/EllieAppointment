using System.Globalization;

namespace EllieAppointment.Domain.Branding;

/// <summary>The three standard designs of a client's public site. Each has its own layout, type, and spacing.</summary>
public enum SiteDesign
{
    /// <summary>Light and rounded: centered hero on a soft band, service cards.</summary>
    Fresh = 1,

    /// <summary>Dark bands, a full-width hero photo, square corners, uppercase headings.</summary>
    Bold = 2,

    /// <summary>Serif headings, a split hero with an arched photo, thin lines, a price list.</summary>
    Elegant = 3,
}

/// <param name="Primary">The brand color: buttons, links, highlights.</param>
/// <param name="Background">The page.</param>
/// <param name="Text">Body text, and the dark bands of the Bold design.</param>
public sealed record ThemeColors(HexColor Primary, HexColor Background, HexColor Text)
{
    /// <summary>WCAG AA for body text.</summary>
    public const double MinTextContrast = 4.5;

    /// <summary>The colors a new client starts with, and that the super-admin can go back to.</summary>
    public static ThemeColors DefaultsFor(SiteDesign design) => design switch
    {
        SiteDesign.Bold => new(HexColor.Parse("#f5b700"), HexColor.Parse("#ffffff"), HexColor.Parse("#141414")),
        SiteDesign.Elegant => new(HexColor.Parse("#7a3e65"), HexColor.Parse("#faf7f2"), HexColor.Parse("#2d2a26")),
        _ => new(HexColor.Parse("#0f766e"), HexColor.Parse("#ffffff"), HexColor.Parse("#1f2933")),
    };

    /// <summary>
    /// Only text on the background is the super-admin's to get right. Everything else is derived so that it stays
    /// readable (see <see cref="ThemePalette"/>), so a faint brand color is never refused, just used with care.
    /// </summary>
    /// <returns>Why the combination is unreadable, or null when it is fine.</returns>
    public string? FindReadabilityProblem()
    {
        var contrast = Text.ContrastWith(Background);
        return contrast >= MinTextContrast
            ? null
            : string.Create(
                CultureInfo.InvariantCulture,
                $"The text color is hard to read on the background color (contrast {Math.Floor(contrast * 10) / 10:0.0}:1, at least {MinTextContrast}:1 is needed). Choose a darker text or a lighter background, or the reverse.");
    }
}
