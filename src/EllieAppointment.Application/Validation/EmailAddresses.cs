using System.Diagnostics.CodeAnalysis;
using System.Net.Mail;

namespace EllieAppointment.Application.Validation;

public static class EmailAddresses
{
    public const int MaxLength = 254;

    /// <summary>One plain address (no display name, no list), trimmed.</summary>
    public static bool TryNormalize(string? input, [NotNullWhen(true)] out string? address)
    {
        address = null;
        var trimmed = input?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength
            || !MailAddress.TryCreate(trimmed, out var parsed) || parsed.DisplayName.Length > 0 || parsed.Address != trimmed)
        {
            return false;
        }

        address = parsed.Address;
        return true;
    }
}
