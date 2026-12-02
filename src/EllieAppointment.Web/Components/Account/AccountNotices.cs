namespace EllieAppointment.Web.Components.Account;

/// <summary>
/// The fixed texts of the sign-in pages. Pages pass only a notice key in the address, never text, so a crafted link
/// cannot put its own words on the page.
/// </summary>
public static class AccountNotices
{
    public const string PasswordSet = "password-set";

    public const string InvalidSignIn = "The email or password is not correct.";

    public const string LockedOut = "Too many attempts. This account is locked for 15 minutes; you can also reset your password.";

    public const string ClientInactive = "Your business's account is not active right now. Please contact us to restore access.";

    public const string InvalidCode = "That code is not correct. Check your authenticator app and try again.";

    public const string SignInExpired = "Your sign-in took too long. Please sign in again.";

    public const string InvalidLink = "This link is not valid or has expired. Ask for a new one.";
}
