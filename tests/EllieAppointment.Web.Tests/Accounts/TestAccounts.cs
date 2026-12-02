using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Accounts;

internal sealed record TestAccount(Guid Id, string Email, string Password, string? AuthenticatorKey, AccountKind Kind);

internal static class TestAccounts
{
    public const string Password = "correct horse battery";

    /// <summary>An account created through Identity, optionally with an authenticator already set up.</summary>
    public static async Task<TestAccount> CreateAsync(WebAppFactory app, AccountKind kind, Guid? clientId, bool withAuthenticator, CancellationToken cancellationToken)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var email = $"u{Guid.NewGuid():N}@example.com";
        var user = new AppUser(email, "Ana Cruz", kind, clientId, DateTimeOffset.UtcNow) { EmailConfirmed = true };

        (await userManager.CreateAsync(user, Password)).Succeeded.Should().BeTrue();

        string? key = null;
        if (withAuthenticator)
        {
            await userManager.ResetAuthenticatorKeyAsync(user);
            key = await userManager.GetAuthenticatorKeyAsync(user);
            await userManager.SetTwoFactorEnabledAsync(user, true);
        }

        return new TestAccount(user.Id, email, Password, key, kind);
    }

    public static async Task<string> NewRecoveryCodeAsync(WebAppFactory app, Guid userId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        return (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user!, 10))?.First() ?? throw new InvalidOperationException("No recovery codes.");
    }

    public static async Task SetClientStatusAsync(WebAppFactory app, Guid clientId, string status, CancellationToken cancellationToken)
    {
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync($"UPDATE clients SET status = {status} WHERE id = {clientId}", cancellationToken);
    }

    /// <summary>Signs in through the real pages: password, then the authenticator code.</summary>
    public static async Task SignInAsync(this AdminBrowser browser, TestAccount account)
    {
        var loginPath = account.Kind == AccountKind.SuperAdmin ? "/super/login" : "/admin/login";
        var next = await browser.SubmitForRedirectAsync(loginPath, "login", new Dictionary<string, string>
        {
            ["Input.Email"] = account.Email,
            ["Input.Password"] = account.Password,
        });
        next.Should().StartWith("/account/two-factor");

        await browser.SubmitForRedirectAsync(next, "two-factor", new Dictionary<string, string>
        {
            ["Input.Code"] = Totp.Code(account.AuthenticatorKey!),
        });
    }
}
