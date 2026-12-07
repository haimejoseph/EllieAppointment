using System.ComponentModel.DataAnnotations;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;
using QRCoder;

namespace EllieAppointment.Web.Components.Account.Pages;

public partial class SetupAuthenticator
{
    [Inject]
    private SignInManager<AppUser> SignInManager { get; set; } = default!;

    [Inject]
    private UserManager<AppUser> UserManager { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private AppUser? _user;
    private string _sharedKey = "";
    private string _qrCodeDataUri = "";
    private string _home = AdminAreas.AdminHome;
    private string? _error;
    private IReadOnlyList<string>? _recoveryCodes;

    [CascadingParameter]
    private HttpContext HttpContext { get; set; } = default!;

    [SupplyParameterFromForm]
    private CodeInput Input { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        Input ??= new();

        _user = await UserManager.GetUserAsync(HttpContext.User);
        if (_user is null)
        {
            await SignInManager.SignOutAsync();
            Navigation.NavigateTo(AdminAreas.AdminLogin);
            return;
        }

        _home = AdminAreas.HomeFor(_user.Kind);
        if (_user.TwoFactorEnabled)
        {
            Navigation.NavigateTo(_home);
            return;
        }

        var key = await UserManager.GetAuthenticatorKeyAsync(_user);
        if (string.IsNullOrEmpty(key))
        {
            await UserManager.ResetAuthenticatorKeyAsync(_user);
            key = await UserManager.GetAuthenticatorKeyAsync(_user);
        }

        _sharedKey = key!;
        _qrCodeDataUri = QrCodeDataUri(AuthenticatorUri(_user.Email!, _sharedKey));
    }

    private async Task EnableAsync()
    {
        if (_user is null || _user.TwoFactorEnabled)
        {
            return;
        }

        var code = Input.Code.Replace(" ", "").Replace("-", "");
        var isValid = await UserManager.VerifyTwoFactorTokenAsync(_user, UserManager.Options.Tokens.AuthenticatorTokenProvider, code);
        if (!isValid)
        {
            _error = AccountNotices.InvalidCode;
            return;
        }

        await UserManager.SetTwoFactorEnabledAsync(_user, true);
        _recoveryCodes = (await UserManager.GenerateNewTwoFactorRecoveryCodesAsync(_user, 10))!.ToList();

        // A new session cookie with the two-factor marker and the client; enabling 2FA also ended the old one.
        await SignInManager.RefreshSignInAsync(_user);
    }

    private static string AuthenticatorUri(string email, string key) =>
        $"otpauth://totp/{Uri.EscapeDataString("EllieAppointment")}:{Uri.EscapeDataString(email)}?secret={key}&issuer=EllieAppointment&digits=6";

    private static string QrCodeDataUri(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data).GetGraphic(5);
        return $"data:image/png;base64,{Convert.ToBase64String(png)}";
    }

    private static string FormatKey(string key) =>
        string.Join(' ', key.ToLowerInvariant().Chunk(4).Select(chunk => new string(chunk)));

    private sealed class CodeInput
    {
        [Required, StringLength(10, MinimumLength = 6)]
        public string Code { get; set; } = "";
    }
}
