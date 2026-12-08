using System.Globalization;

namespace EllieAppointment.Domain.Branding;

/// <summary>An opaque sRGB color, written as <c>#rrggbb</c>. Contrast follows WCAG 2.2.</summary>
public readonly record struct HexColor(byte Red, byte Green, byte Blue)
{
    public static HexColor White { get; } = new(255, 255, 255);

    public static HexColor Black { get; } = new(0, 0, 0);

    /// <summary>Accepts <c>#rrggbb</c> or <c>#rgb</c>, in either case, with or without the <c>#</c>.</summary>
    public static bool TryParse(string? text, out HexColor color)
    {
        color = default;
        var value = text?.Trim().TrimStart('#') ?? "";
        if (value.Length == 3)
        {
            value = string.Concat(value.Select(digit => $"{digit}{digit}"));
        }

        if (value.Length != 6 || !int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            return false;
        }

        color = new HexColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    public static HexColor Parse(string text) =>
        TryParse(text, out var color) ? color : throw new FormatException($"'{text}' is not a color such as #1a2b3c.");

    /// <summary>0 for black, 1 for white.</summary>
    public double Luminance => (0.2126 * Linear(Red)) + (0.7152 * Linear(Green)) + (0.0722 * Linear(Blue));

    /// <summary>From 1 (the same) to 21 (black on white). Body text needs 4.5, large text and shapes 3.</summary>
    public double ContrastWith(HexColor other)
    {
        var (lighter, darker) = Luminance >= other.Luminance ? (Luminance, other.Luminance) : (other.Luminance, Luminance);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>Blends toward <paramref name="other"/>: 0 keeps this color, 1 gives <paramref name="other"/>.</summary>
    public HexColor MixWith(HexColor other, double amount) =>
        new(Blend(Red, other.Red, amount), Blend(Green, other.Green, amount), Blend(Blue, other.Blue, amount));

    public override string ToString() => $"#{Red:x2}{Green:x2}{Blue:x2}";

    private static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static byte Blend(byte from, byte to, double amount) => (byte)Math.Round(from + ((to - from) * Math.Clamp(amount, 0, 1)));
}
