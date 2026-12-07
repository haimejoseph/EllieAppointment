using System.ComponentModel.DataAnnotations;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Web.Components.Account.Pages;

public partial class SetPassword
{
    [Inject]
    private UserManager<AppUser> UserManager { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private List<string> _errors = [];

    [SupplyParameterFromForm]
    private PasswordInput Input { get; set; } = default!;

    protected override void OnInitialized() => Input ??= new();

    [SupplyParameterFromQuery]
    private Guid UserId { get; set; }

    [SupplyParameterFromQuery]
    private string? Code { get; set; }

    [CascadingParameter]
    private HttpContext HttpContext { get; set; } = default!;

    private bool IsInvite => HttpContext.Request.Path.StartsWithSegments(AccountLinks.AcceptInvitePath);

    private async Task SetAsync()
    {
        var token = AccountLinks.DecodeToken(Code);
        var user = UserId == Guid.Empty ? null : await UserManager.FindByIdAsync(UserId.ToString());
        if (user is null || token is null)
        {
            _errors = [AccountNotices.InvalidLink];
            return;
        }

        IdentityResult result;
        if (IsInvite)
        {
            // An invite sets the first password; once one exists the link is used up.
            var isValid = !await UserManager.HasPasswordAsync(user)
                && await UserManager.VerifyUserTokenAsync(user, InviteTokenProvider.ProviderName, InviteTokenProvider.Purpose, token);
            if (!isValid)
            {
                _errors = [AccountNotices.InvalidLink];
                return;
            }

            result = await UserManager.AddPasswordAsync(user, Input.Password);
        }
        else
        {
            result = await UserManager.ResetPasswordAsync(user, token, Input.Password);
        }

        if (!result.Succeeded)
        {
            _errors = result.Errors
                .Select(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken) ? AccountNotices.InvalidLink : error.Description)
                .Distinct()
                .ToList();
            return;
        }

        // The link was emailed to this address, so opening it proves the address.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await UserManager.UpdateAsync(user);
        }

        Navigation.NavigateTo($"{AdminAreas.LoginFor(user.Kind)}?Notice={AccountNotices.PasswordSet}");
    }

    private sealed class PasswordInput
    {
        [Required, StringLength(256, MinimumLength = 12, ErrorMessage = "Use at least 12 characters.")]
        public string Password { get; set; } = "";

        [Compare(nameof(Password), ErrorMessage = "The two passwords are not the same.")]
        public string ConfirmPassword { get; set; } = "";
    }
}
