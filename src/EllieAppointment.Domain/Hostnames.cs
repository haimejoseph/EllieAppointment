using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace EllieAppointment.Domain;

/// <summary>
/// One spelling per hostname, so a lookup by host is an exact string match: lowercase ASCII (international
/// names become punycode), no trailing dot, letters, digits, and hyphens only. Ports are not accepted here;
/// the web layer removes them first.
/// </summary>
public static class Hostnames
{
    private const int MaxLength = 253;

    private static readonly IdnMapping _idn = new() { UseStd3AsciiRules = true };

    public static bool TryNormalize(string? input, [NotNullWhen(true)] out string? hostname)
    {
        hostname = null;
        var candidate = input?.Trim();
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        if (candidate.EndsWith('.'))
        {
            candidate = candidate[..^1];
        }

        string ascii;
        try
        {
            ascii = _idn.GetAscii(candidate);
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (ascii.Length > MaxLength)
        {
            return false;
        }

        hostname = ascii.ToLowerInvariant();
        return true;
    }

    public static string Normalize(string input) =>
        TryNormalize(input, out var hostname)
            ? hostname
            : throw new ArgumentException($"'{input}' is not a valid hostname.", nameof(input));
}
