using EllieAppointment.Application.Accounts;

namespace EllieAppointment.Web.Accounts;

/// <summary>
/// The admin address has two areas: <c>/admin</c> for owners and branch managers, <c>/super</c> for the
/// super-admin, each with its own sign-in page, and <c>/account</c> for the sign-in steps they share.
/// </summary>
public static class AdminAreas
{
    public const string AdminHome = "/admin";
    public const string SuperHome = "/super";
    public const string AdminLogin = "/admin/login";
    public const string SuperLogin = "/super/login";
    public const string Account = "/account";
    public const string TwoFactor = "/account/two-factor";
    public const string RecoveryCode = "/account/recovery-code";
    public const string SetupAuthenticator = "/account/setup-authenticator";
    public const string ForgotPassword = "/account/forgot-password";
    public const string SetPassword = "/account/set-password";
    public const string AccessDenied = "/account/access-denied";
    public const string Logout = "/account/logout";

    /// <summary>Paths that exist only on the admin address.</summary>
    public static bool IsAdminAddressPath(PathString path) =>
        path.StartsWithSegments(AdminHome) || path.StartsWithSegments(SuperHome) || path.StartsWithSegments(Account);

    /// <summary>The areas that run as Interactive Server; the sign-in pages inside them opt out.</summary>
    public static bool IsInteractivePath(PathString path) =>
        path.StartsWithSegments(AdminHome) || path.StartsWithSegments(SuperHome);

    /// <summary>Form posts that try passwords, codes, or emails, and so are rate limited per IP address.</summary>
    public static bool IsSignInPath(PathString path) =>
        path.StartsWithSegments(AdminLogin) || path.StartsWithSegments(SuperLogin) || path.StartsWithSegments(Account);

    public static string HomeFor(AccountKind kind) => kind == AccountKind.SuperAdmin ? SuperHome : AdminHome;

    public static string LoginFor(AccountKind kind) => kind == AccountKind.SuperAdmin ? SuperLogin : AdminLogin;

    /// <summary>The sign-in page for a page someone tried to open.</summary>
    public static string LoginForPath(string? path) =>
        path is not null && new PathString(path.Split('?')[0]).StartsWithSegments(SuperHome) ? SuperLogin : AdminLogin;

    /// <summary>
    /// The return address after sign-in when it is safe: a local path inside the user's own area. Anything else
    /// (another site, <c>//host</c>, the other area) goes to the area's home page.
    /// </summary>
    public static string SafeReturnUrl(string? returnUrl, AccountKind kind)
    {
        var home = HomeFor(kind);
        if (string.IsNullOrEmpty(returnUrl)
            || returnUrl[0] != '/'
            || returnUrl.StartsWith("//", StringComparison.Ordinal)
            || returnUrl.StartsWith("/\\", StringComparison.Ordinal)
            || returnUrl.Any(char.IsControl))
        {
            return home;
        }

        var path = new PathString(returnUrl.Split('?', '#')[0]);
        return path.StartsWithSegments(home) && !path.StartsWithSegments(LoginFor(kind)) ? returnUrl : home;
    }
}
