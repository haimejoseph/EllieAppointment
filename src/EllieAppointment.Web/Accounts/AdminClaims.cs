namespace EllieAppointment.Web.Accounts;

/// <summary>Claims added at sign-in by <see cref="AppClaimsPrincipalFactory"/>, besides Identity's own.</summary>
public static class AdminClaims
{
    /// <summary>
    /// Present only when the user has an authenticator set up. Every admin page requires it, so a session from a
    /// password alone can reach nothing but the authenticator setup page.
    /// </summary>
    public const string TwoFactor = "ellie:2fa";

    public const string FullName = "ellie:name";
}
