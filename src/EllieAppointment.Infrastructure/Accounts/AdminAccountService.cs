using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EllieAppointment.Infrastructure.Accounts;

/// <summary>
/// Carries out account changes with Identity. Each call gets its own scope, so a long-lived interactive screen never
/// keeps one Identity data context open.
/// </summary>
internal sealed class AdminAccountService(
    IServiceScopeFactory scopeFactory,
    IEmailSender emailSender,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<AdminAccountService> logger) : IAdminAccounts
{
    public async Task<IReadOnlyList<AdminAccountInfo>> ListForClientAsync(Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var now = timeProvider.GetUtcNow();

        return await userManager.Users
            .Where(user => user.ClientId == clientId)
            .OrderBy(user => user.Kind).ThenBy(user => user.FullName)
            .Select(user => new AdminAccountInfo(
                user.Id,
                user.ClientId,
                user.FullName,
                user.Email!,
                user.Kind,
                user.PasswordHash != null,
                user.TwoFactorEnabled,
                user.LockoutEnd != null && user.LockoutEnd > now))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var now = timeProvider.GetUtcNow();

        return await userManager.Users
            .Where(user => user.Id == userId)
            .Select(user => new AdminAccountInfo(
                user.Id,
                user.ClientId,
                user.FullName,
                user.Email!,
                user.Kind,
                user.PasswordHash != null,
                user.TwoFactorEnabled,
                user.LockoutEnd != null && user.LockoutEnd > now))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> IsEmailTakenAsync(string email, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync(email) is not null;
    }

    public async Task<IReadOnlyList<string>> ListSuperAdminEmailsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().Users
            .Where(user => user.Kind == AccountKind.SuperAdmin && user.PasswordHash != null)
            .Select(user => user.Email!)
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<Guid>> InviteAsync(AccountInvitation invitation, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var user = new AppUser(invitation.Email, invitation.FullName, invitation.Kind, invitation.ClientId, timeProvider.GetUtcNow());
        var created = await userManager.CreateAsync(user);
        if (!created.Succeeded)
        {
            return Result.Failure<Guid>(string.Join(" ", created.Errors.Select(error => error.Description)));
        }

        var sent = await SendInviteAsync(userManager, user, invitation.BusinessName, cancellationToken);
        return sent.Succeeded ? Result.Of(user.Id) : Result.Failure<Guid>(sent.Error!);
    }

    public async Task<Result> ResendInviteAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        if (await userManager.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return Result.Failure("That account no longer exists.");
        }

        if (await userManager.HasPasswordAsync(user))
        {
            return Result.Failure("This person has already accepted the invite. They can use \"Forgot your password?\" if needed.");
        }

        var businessName = user.ClientId is { } clientId
            ? await scope.ServiceProvider.GetRequiredService<Persistence.SystemDbContext>().Clients
                .Where(client => client.Id == clientId).Select(client => client.Name).SingleOrDefaultAsync(cancellationToken)
            : null;

        return await SendInviteAsync(userManager, user, businessName, cancellationToken);
    }

    public async Task<Result> RemoveAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        if (await userManager.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return Result.Failure("That account no longer exists.");
        }

        var deleted = await userManager.DeleteAsync(user);
        return deleted.Succeeded ? Result.Success : Result.Failure(string.Join(" ", deleted.Errors.Select(error => error.Description)));
    }

    public async Task<Result> ResetAuthenticatorAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        if (await userManager.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return Result.Failure("That account no longer exists.");
        }

        // Both change the security stamp, which ends the person's open sessions.
        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);

        var message = new EmailContent()
            .Paragraph($"Hello {user.FullName},")
            .Paragraph("The authenticator for your EllieAppointment admin account was reset, for example after a lost phone. The next time you sign in, you will set up your authenticator app again.")
            .Paragraph("If you did not ask for this, reply to this email or contact us straight away.")
            .ToMessage(user.Email!, "Your authenticator was reset");
        await SendAsync(message, user.Id, cancellationToken);
        return Result.Success;
    }

    private async Task<Result> SendInviteAsync(UserManager<AppUser> userManager, AppUser user, string? businessName, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(configuration[AccountLinks.AdminUrlKey], UriKind.Absolute, out var adminUrl))
        {
            throw new InvalidOperationException($"Configuration value '{AccountLinks.AdminUrlKey}' must be the admin address, for example https://admin.example.com.");
        }

        var token = await userManager.GenerateUserTokenAsync(user, InviteTokenProvider.ProviderName, InviteTokenProvider.Purpose);
        var link = AccountLinks.AcceptInvite(adminUrl, user.Id, token);
        var role = (user.Kind, businessName) switch
        {
            (AccountKind.SuperAdmin, _) => "a super-admin of EllieAppointment",
            (AccountKind.Owner, { } name) => $"the owner of {name} on EllieAppointment",
            (_, { } name) => $"a branch manager of {name} on EllieAppointment",
            _ => "an EllieAppointment admin",
        };

        var message = new EmailContent()
            .Paragraph($"Hello {user.FullName},")
            .Paragraph($"You have been invited as {role}. Use this link within 7 days to set your password:")
            .Link("Set your password", link)
            .Paragraph("At your first sign-in you will also set up an authenticator app on your phone, for a second sign-in step.")
            .ToMessage(user.Email!, "Your EllieAppointment admin invite");

        return await SendAsync(message, user.Id, cancellationToken)
            ? Result.Success
            : Result.Failure("The invite email could not be sent. Try \"Resend invite\" later.");
    }

    private async Task<bool> SendAsync(EmailMessage message, Guid userId, CancellationToken cancellationToken)
    {
        var result = await emailSender.SendAsync(message, cancellationToken);
        if (!result.Succeeded)
        {
            logger.LogWarning("An account email for user {UserId} was not sent: {Error}", userId, result.Error);
        }

        return result.Succeeded;
    }
}
