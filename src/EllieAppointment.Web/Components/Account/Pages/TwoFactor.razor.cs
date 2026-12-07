using System.ComponentModel.DataAnnotations;
using EllieAppointment.Application.Audit;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Web.Components.Account.Pages;

public partial class TwoFactor
{
    [Inject]
    private SignInManager<AppUser> SignInManager { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IAuditLog Audit { get; set; } = default!;

    private string? _error;
    private AppUser? _user;

    [SupplyParameterFromForm]
    private CodeInput Input { get; set; } = default!;

    [SupplyParameterFromQuery]
    private string? ReturnUrl { get; set; }

    protected override async Task OnInitializedAsync()
    {
        Input ??= new();

        // Set by the password step; it expires after a few minutes.
        _user = await SignInManager.GetTwoFactorAuthenticationUserAsync();
        if (_user is null)
        {
            _error = AccountNotices.SignInExpired;
        }
    }

    private async Task VerifyAsync()
    {
        if (_user is null)
        {
            return;
        }

        var code = Input.Code.Replace(" ", "").Replace("-", "");
        var result = await SignInManager.TwoFactorAuthenticatorSignInAsync(code, isPersistent: false, rememberClient: false);

        if (result.Succeeded)
        {
            await Audit.RecordAsync(_user.ClientId, AuditActions.SignedIn, "Signed in with the authenticator.", _user.Id, CancellationToken.None, new CurrentAdminInfo(_user.Id, _user.FullName, _user.Kind));
            Navigation.NavigateTo(AdminAreas.SafeReturnUrl(ReturnUrl, _user.Kind));
        }
        else
        {
            _error = result.IsLockedOut ? AccountNotices.LockedOut : result.IsNotAllowed ? AccountNotices.ClientInactive : AccountNotices.InvalidCode;
        }
    }

    private sealed class CodeInput
    {
        [Required, StringLength(10, MinimumLength = 6)]
        public string Code { get; set; } = "";
    }
}
