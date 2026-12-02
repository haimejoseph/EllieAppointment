using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace EllieAppointment.Web.Accounts;

/// <summary>Links sent by email. Identity's tokens are base64url-encoded so they survive email clients and URLs.</summary>
public static class AccountLinks
{
    /// <summary>The link that sets a password: used for invites, the first super-admin, and forgotten passwords.</summary>
    public static Uri SetPassword(Uri adminBaseUri, Guid userId, string passwordResetToken) =>
        new(adminBaseUri, $"{AdminAreas.SetPassword.TrimStart('/')}?userId={userId}&code={EncodeToken(passwordResetToken)}");

    public static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    /// <returns>The token, or null when the link was cut or changed.</returns>
    public static string? DecodeToken(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
