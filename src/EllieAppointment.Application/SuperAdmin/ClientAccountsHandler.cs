using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Validation;
using EllieAppointment.Domain;

namespace EllieAppointment.Application.SuperAdmin;

/// <summary>
/// The super-admin's help with a client's admin accounts: invite the owner, resend an invite, and reset an
/// authenticator after a lost phone. A client has one owner.
/// </summary>
public sealed class ClientAccountsHandler(IClientAdministrationStore store, IAdminAccounts accounts)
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
        return invited.Succeeded ? Result.Success : Result.Failure(invited.Error!);
    }

    public Task<Result> ResendInviteAsync(Guid userId, CancellationToken cancellationToken) =>
        accounts.ResendInviteAsync(userId, cancellationToken);

    public Task<Result> ResetAuthenticatorAsync(Guid userId, CancellationToken cancellationToken) =>
        accounts.ResetAuthenticatorAsync(userId, cancellationToken);
}
