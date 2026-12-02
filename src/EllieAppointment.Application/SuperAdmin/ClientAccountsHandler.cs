using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Validation;
using EllieAppointment.Domain;

namespace EllieAppointment.Application.SuperAdmin;

/// <summary>
/// The super-admin's help with a client's admin accounts: invite the owner, resend an invite, and reset an
/// authenticator after a lost phone. A client has one owner.
/// </summary>
public sealed class ClientAccountsHandler(IClientAdministrationStore store, IAdminAccounts accounts, IAuditLog audit)
{
    public const int MaxFullNameLength = 200;

    public async Task<Result> InviteOwnerAsync(Guid clientId, string fullName, string email, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > MaxFullNameLength)
        {
            return Result.Failure($"Enter the owner's name, up to {MaxFullNameLength} characters.");
        }

        if (!EmailAddresses.TryNormalize(email, out var address))
        {
            return Result.Failure("Enter the owner's email address.");
        }

        if (await store.GetAsync(clientId, cancellationToken) is not { } client)
        {
            return Result.Failure("That client no longer exists.");
        }

        var existing = await accounts.ListForClientAsync(clientId, cancellationToken);
        if (existing.Any(account => account.Kind == AccountKind.Owner))
        {
            return Result.Failure("This client already has an owner.");
        }

        if (await accounts.IsEmailTakenAsync(address, cancellationToken))
        {
            return Result.Failure($"{address} already has an account. An email can belong to one business only.");
        }

        var invited = await accounts.InviteAsync(
            new AccountInvitation(clientId, AccountKind.Owner, address, fullName.Trim(), client.Name), cancellationToken);
        if (!invited.Succeeded)
        {
            return Result.Failure(invited.Error!);
        }

        await audit.RecordAsync(clientId, AuditActions.AccountInvited, $"Invited {fullName.Trim()} ({address}) as owner.", invited.Value, cancellationToken);
        return Result.Success;
    }

    public Task<Result> ResendInviteAsync(Guid userId, CancellationToken cancellationToken) =>
        AuditedAsync(userId, accounts.ResendInviteAsync, AuditActions.InviteResent, "Sent the invite to {0} again.", cancellationToken);

    public Task<Result> ResetAuthenticatorAsync(Guid userId, CancellationToken cancellationToken) =>
        AuditedAsync(userId, accounts.ResetAuthenticatorAsync, AuditActions.AuthenticatorReset, "Reset the authenticator of {0}.", cancellationToken);

    private async Task<Result> AuditedAsync(
        Guid userId,
        Func<Guid, CancellationToken, Task<Result>> action,
        string auditAction,
        string summaryFormat,
        CancellationToken cancellationToken)
    {
        var account = await accounts.FindAsync(userId, cancellationToken);
        var result = await action(userId, cancellationToken);
        if (result.Succeeded && account is not null)
        {
            await audit.RecordAsync(account.ClientId, auditAction, string.Format(System.Globalization.CultureInfo.InvariantCulture, summaryFormat, $"{account.FullName} ({account.Email})"), userId, cancellationToken);
        }

        return result;
    }
}
