using System.ComponentModel.DataAnnotations;
using EllieAppointment.Application.Email;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Web.Components.Account.Pages;

public partial class ForgotPassword
{
    [Inject]
    private UserManager<AppUser> UserManager { get; set; } = default!;

    [Inject]
    private IEmailSender EmailSender { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private ILogger<ForgotPassword> Logger { get; set; } = default!;

    private bool _sent;

    [SupplyParameterFromForm]
    private EmailInput Input { get; set; } = default!;

    [SupplyParameterFromQuery]
    private string? ReturnUrl { get; set; }

    // One of the two sign-in pages, never the value from the query itself.
    private string LoginUrl => ReturnUrl == AdminAreas.SuperLogin ? AdminAreas.SuperLogin : AdminAreas.AdminLogin;

    protected override void OnInitialized() => Input ??= new();

    private async Task SendAsync()
    {
        // The same answer whether or not the account exists, so the page cannot be used to find accounts.
        _sent = true;

        if (await UserManager.FindByEmailAsync(Input.Email) is not { } user)
        {
            return;
        }

        var token = await UserManager.GeneratePasswordResetTokenAsync(user);
        var link = AccountLinks.SetPassword(new Uri(Navigation.BaseUri), user.Id, token);
        var message = new EmailContent()
            .Paragraph($"Hello {user.FullName},")
            .Paragraph("Someone asked to set a new password for your EllieAppointment account. If it was you, use this link within 3 hours:")
            .Link("Set a new password", link)
            .Paragraph("If you did not ask for this, you can ignore this email; your password stays the same.")
            .ToMessage(user.Email!, "Set a new EllieAppointment password");

        var result = await EmailSender.SendAsync(message, CancellationToken.None);
        if (!result.Succeeded)
        {
            Logger.LogWarning("The password reset email for user {UserId} was not sent: {Error}", user.Id, result.Error);
        }
    }

    private sealed class EmailInput
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = "";
    }
}
