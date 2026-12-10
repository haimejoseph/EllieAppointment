using System.Security.Cryptography;

namespace EllieAppointment.Web.Security;

/// <summary>
/// A random value for one request. The content security policy lets an inline script run only when it carries this
/// value, so a script injected into a page cannot run: it cannot know the value in advance.
/// Kept on the request, not in a scoped service, because error and "not found" pages are rendered again in a new
/// scope of the same request, and must use the value already sent in the header.
/// </summary>
public static class CspNonce
{
    private static readonly object _key = new();

    public static string For(HttpContext context)
    {
        if (context.Items[_key] is not string nonce)
        {
            nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            context.Items[_key] = nonce;
        }

        return nonce;
    }
}
