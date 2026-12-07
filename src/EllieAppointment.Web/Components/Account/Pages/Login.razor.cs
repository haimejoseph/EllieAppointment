using System.ComponentModel.DataAnnotations;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Web.Components.Account.Pages;

public partial class Login
{
    [Inject]
    private SignInManager<AppUser> SignInManager { get; set; } = default!;

    [Inject]
    private UserManager<AppUser> UserManager { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IAuditLog Audit { get; set; } = default!;

    private string? _error;

    [CascadingParameter]
    private HttpContext HttpContext { get; set; } = default!;

    [SupplyParameterFromForm]
    private LoginInput Input { get; set; } = default!;

    protected override void OnInitialized() => Input ??= new();

    [SupplyParameterFromQuery]
    private string? ReturnUrl { get; set; }

    [SupplyParameterFromQuery]
    private string? Notice { get; set; }

    private bool IsSuperAdminArea => HttpContext.Request.Path.StartsWithSegments(AdminAreas.SuperHome);

    private string ForgotPasswordUrl => IsSuperAdminArea
        ? $"{AdminAreas.ForgotPassword}?ReturnUrl={Uri.EscapeDataString(AdminAreas.SuperLogin)}"
        : AdminAreas.ForgotPassword;

    private string Heading => IsSuperAdminArea ? "Super-admin sign-in" : "Sign in";

    private async Task SignInAsync()
    {
        // The other area's accounts are answered like unknown ones: each sign-in page knows only its own users.
        var user = await UserManager.FindByEmailAsync(Input.Email);
        if (user is null || (user.Kind == AccountKind.SuperAdmin) != IsSuperAdminArea)
        {
            _error = AccountNotices.InvalidSignIn;
            return;
        }

        var result = await SignInManager.PasswordSignInAsync(user, Input.Password, isPersistent: false, lockoutOnFailure: true);
        var returnUrl = AdminAreas.SafeReturnUrl(ReturnUrl, user.Kind);

        if (result.Succeeded)
        {
            // Only accounts without an authenticator get here; they can do nothing but set one up.
            await Audit.RecordAsync(user.ClientId, AuditActions.SignedIn, "Signed in with a password, to set up the authenticator.", user.Id, CancellationToken.None, new CurrentAdminInfo(user.Id, user.FullName, user.Kind));
            Navigation.NavigateTo(user.TwoFactorEnabled ? returnUrl : AdminAreas.SetupAuthenticator);
        }
        else if (result.RequiresTwoFactor)
        {
            Navigation.NavigateTo($"{AdminAreas.TwoFactor}?ReturnUrl={Uri.EscapeDataString(returnUrl)}");
        }
        else if (result.IsLockedOut)
        {
            _error = AccountNotices.LockedOut;
        }
        else if (result.IsNotAllowed)
        {
            // Identity refuses an inactive client before it checks the password; check it here, counting a wrong
            // one towards lockout, so the message reveals nothing to someone without the password.
            if (await UserManager.CheckPasswordAsync(user, Input.Password))
            {
                _error = AccountNotices.ClientInactive;
            }
            else
            {
                await UserManager.AccessFailedAsync(user);
                _error = AccountNotices.InvalidSignIn;
            }
        }
        else
        {
            _error = AccountNotices.InvalidSignIn;
        }
    }

    private sealed class LoginInput
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = "";

        [Required, StringLength(256), DataType(DataType.Password)]
        public string Password { get; set; } = "";
    }
}
