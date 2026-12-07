using System.ComponentModel.DataAnnotations;
using EllieAppointment.Application.Audit;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Web.Components.Account.Pages;

public partial class RecoveryCode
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

        var result = await SignInManager.TwoFactorRecoveryCodeSignInAsync(Input.Code.Replace(" ", ""));

        if (result.Succeeded)
        {
            await Audit.RecordAsync(_user.ClientId, AuditActions.SignedIn, "Signed in with a recovery code.", _user.Id, CancellationToken.None, new CurrentAdminInfo(_user.Id, _user.FullName, _user.Kind));
            Navigation.NavigateTo(AdminAreas.SafeReturnUrl(ReturnUrl, _user.Kind));
        }
        else
        {
            _error = result.IsLockedOut ? AccountNotices.LockedOut : result.IsNotAllowed ? AccountNotices.ClientInactive : "That recovery code is not correct or was already used.";
        }
    }

    private sealed class CodeInput
    {
        [Required, StringLength(32)]
        public string Code { get; set; } = "";
    }
}
