using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace EllieAppointment.Infrastructure.Accounts;

/// <summary>
/// Links sent by email or printed by the setup command. Identity's tokens are base64url-encoded so they survive
/// email clients and URLs.
/// </summary>
public static class AccountLinks
{
    /// <summary>The admin address with scheme and port, for links built outside a request (emails, the setup command).</summary>
    public const string AdminUrlKey = "Hosting:AdminUrl";

    public const string SetPasswordPath = "/account/set-password";
    public const string AcceptInvitePath = "/account/accept-invite";

    /// <summary>How long a "set a new password" link works.</summary>
    public static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromHours(3);

    /// <summary>Sets a new password after "forgot password" or for the first super-admin; valid for a few hours.</summary>
    public static Uri SetPassword(Uri adminBaseUri, Guid userId, string passwordResetToken) =>
        Build(adminBaseUri, SetPasswordPath, userId, passwordResetToken);

    /// <summary>Sets the first password of an invited account; valid for 7 days.</summary>
    public static Uri AcceptInvite(Uri adminBaseUri, Guid userId, string inviteToken) =>
        Build(adminBaseUri, AcceptInvitePath, userId, inviteToken);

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

    private static Uri Build(Uri adminBaseUri, string path, Guid userId, string token) =>
        new(adminBaseUri, $"{path.TrimStart('/')}?userId={userId}&code={EncodeToken(token)}");
}
