namespace EllieAppointment.Domain;

/// <summary>
/// Slugs follow DNS label rules (1 to 63 of a-z, 0-9, and hyphens, no hyphen at either end), so a client slug
/// can always become a subdomain and a branch slug is always safe in a URL path.
/// </summary>
public static class Slugs
{
    private const int MaxLength = 63;

    public static bool IsValid(string? slug) =>
        !string.IsNullOrEmpty(slug)
        && slug.Length <= MaxLength
        && slug[0] != '-'
        && slug[^1] != '-'
        && slug.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    /// <summary>A slug made from a display name: "Quezon City" becomes "quezon-city". Empty when nothing usable is left.</summary>
    public static string FromName(string name)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var character in name.Trim().ToLowerInvariant())
        {
            if (character is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                builder.Append(character);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        return slug.Length > MaxLength ? slug[..MaxLength].TrimEnd('-') : slug;
    }

    public static string EnsureValid(string slug, string parameterName) =>
        IsValid(slug)
            ? slug
            : throw new ArgumentException(
                $"'{slug}' is not a valid slug: use 1 to 63 lowercase letters, digits, and hyphens, with no hyphen at either end.",
                parameterName);
}
