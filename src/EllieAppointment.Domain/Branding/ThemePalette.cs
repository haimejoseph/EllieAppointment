namespace EllieAppointment.Domain.Branding;

/// <summary>
/// Every color the site uses, derived from a client's <see cref="ThemeColors"/> so that all text stays readable
/// (at least 4.5:1) on whatever it is drawn on, whatever brand color the client has. A brand color that is too faint
/// for text is darkened toward the text color for links, and buttons in it get an outline in the text color.
/// </summary>
public sealed record ThemePalette(
    HexColor Primary,
    HexColor PrimaryHover,
    HexColor OnPrimary,
    HexColor PrimaryEdge,
    HexColor Link,
    HexColor Background,
    HexColor Surface,
    HexColor Soft,
    HexColor Text,
    HexColor Muted,
    HexColor Border,
    HexColor FieldBorder)
{
    private const double MinShapeContrast = 3;

    /// <param name="colors">Colors that passed <see cref="ThemeColors.FindReadabilityProblem"/>.</param>
    public static ThemePalette From(ThemeColors colors)
    {
        var (primary, background, text) = (colors.Primary, colors.Background, colors.Text);
        var isLight = background.Luminance >= text.Luminance;

        // White reads on a color only when it reaches 4.5:1; otherwise black always does.
        var onPrimary = primary.ContrastWith(HexColor.White) >= ThemeColors.MinTextContrast ? HexColor.White : HexColor.Black;

        // Hovering moves the button away from its text color, so the text gets clearer, not fainter.
        var hover = primary.MixWith(onPrimary == HexColor.White ? HexColor.Black : HexColor.White, 0.15);

        var edge = primary.ContrastWith(background) >= MinShapeContrast ? primary : text;
        var link = Closest(primary, text, candidate => Readable(candidate, background));

        var surface = isLight ? background.MixWith(HexColor.White, 0.6) : background.MixWith(text, 0.06);
        if (!Readable(text, surface) || !Readable(link, surface))
        {
            surface = background;
        }

        var soft = background;
        foreach (var amount in new[] { 0.1, 0.06, 0.03 })
        {
            var candidate = background.MixWith(primary, amount);
            if (Readable(text, candidate) && Readable(link, candidate))
            {
                soft = candidate;
                break;
            }
        }

        var muted = Closest(background, text, candidate => Readable(candidate, background) && Readable(candidate, surface) && Readable(candidate, soft));
        var fieldBorder = Closest(background, text, candidate =>
            candidate.ContrastWith(background) >= MinShapeContrast && candidate.ContrastWith(surface) >= MinShapeContrast);

        return new ThemePalette(
            primary, hover, onPrimary, edge, link, background, surface, soft, text, muted, background.MixWith(text, 0.15), fieldBorder);
    }

    /// <summary>
    /// The pairs of text and the color under it that the site draws, for checking that every one is readable.
    /// </summary>
    public IEnumerable<(string Name, HexColor Foreground, HexColor Background)> TextPairs()
    {
        yield return ("text on background", Text, Background);
        yield return ("text on surface", Text, Surface);
        yield return ("text on soft", Text, Soft);
        yield return ("muted on background", Muted, Background);
        yield return ("muted on surface", Muted, Surface);
        yield return ("muted on soft", Muted, Soft);
        yield return ("link on background", Link, Background);
        yield return ("link on surface", Link, Surface);
        yield return ("link on soft", Link, Soft);
        yield return ("button text", OnPrimary, Primary);
        yield return ("button text on hover", OnPrimary, PrimaryHover);
        yield return ("band text", Background, Text);
    }

    private static bool Readable(HexColor foreground, HexColor background) =>
        foreground.ContrastWith(background) >= ThemeColors.MinTextContrast;

    /// <summary>
    /// The color nearest <paramref name="from"/> on the way to <paramref name="to"/> that passes
    /// <paramref name="isGood"/>, in steps of 5%; <paramref name="to"/> itself when none does sooner.
    /// </summary>
    private static HexColor Closest(HexColor from, HexColor to, Func<HexColor, bool> isGood)
    {
        for (var step = 0; step <= 20; step++)
        {
            var candidate = from.MixWith(to, step / 20.0);
            if (isGood(candidate))
            {
                return candidate;
            }
        }

        return to;
    }
}
