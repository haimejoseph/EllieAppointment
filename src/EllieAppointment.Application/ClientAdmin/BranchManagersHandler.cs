using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Validation;
using EllieAppointment.Domain;

namespace EllieAppointment.Application.ClientAdmin;

public sealed record ManagerInfo(AdminAccountInfo Account, IReadOnlyList<BranchDetails> Branches);

/// <summary>
/// The owner invites branch managers, chooses their branches, and removes them. Accounts live outside the client's
/// own data (Identity uses system access), so every change first checks that the account is a branch manager of
/// the current client: an ID from another business is refused, never acted on.
/// </summary>
public sealed class BranchManagersHandler(
    IBranchStore store,
    IAdminAccounts accounts,
    BranchAccess access,
    IClientContext clientContext,
    IAuditLog audit)
{
    public async Task<IReadOnlyList<ManagerInfo>> ListAsync(CancellationToken cancellationToken)
    {
        if (clientContext.ClientId is not { } clientId || await access.RequireOwnerAsync() is not null)
        {
            return [];
        }

        var branches = await store.ListAsync(cancellationToken);
        var assignments = await store.ListAssignmentsAsync(cancellationToken);
        return (await accounts.ListForClientAsync(clientId, cancellationToken))
            .Where(account => account.Kind == AccountKind.BranchManager)
            .Select(account => new ManagerInfo(
                account,
                branches.Where(branch => assignments.Any(assignment => assignment.UserId == account.Id && assignment.BranchId == branch.Id)).ToList()))
            .ToList();
    }

    public async Task<Result<Guid>> InviteAsync(string fullName, string email, IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken)
    {
        if (clientContext.ClientId is not { } clientId || await access.RequireOwnerAsync() is not null)
        {
            return Result.Failure<Guid>("Only the business owner can do this.");
        }

        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > 200)
        {
            return Result.Failure<Guid>("Enter the manager's name, up to 200 characters.");
        }

        if (!EmailAddresses.TryNormalize(email, out var address))
        {
            return Result.Failure<Guid>("Enter the manager's email address.");
        }

        if (await CheckBranchesAsync(branchIds, cancellationToken) is { } invalid)
        {
            return Result.Failure<Guid>(invalid);
        }

        if (await accounts.IsEmailTakenAsync(address, cancellationToken))
        {
            return Result.Failure<Guid>($"{address} already has an account. An email can belong to one business only.");
        }

        var businessName = await store.ClientNameAsync(cancellationToken);
        var invited = await accounts.InviteAsync(
            new AccountInvitation(clientId, AccountKind.BranchManager, address, fullName.Trim(), businessName), cancellationToken);
        if (!invited.Succeeded)
        {
            return invited;
        }

        await store.SetManagerBranchesAsync(invited.Value, branchIds, cancellationToken);
        await audit.RecordAsync(clientId, AuditActions.AccountInvited, $"Invited {fullName.Trim()} ({address}) as branch manager.", invited.Value, cancellationToken);
        return invited;
    }

    public async Task<Result> ChangeBranchesAsync(Guid userId, IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken)
    {
        if (await FindManagerAsync(userId, cancellationToken) is not { } manager)
        {
            return Result.Failure(NotYourManager);
        }

        if (await CheckBranchesAsync(branchIds, cancellationToken) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        await store.SetManagerBranchesAsync(userId, branchIds, cancellationToken);
        await audit.RecordAsync(clientContext.ClientId, AuditActions.ManagerBranchesChanged, $"Changed the branches of {manager.FullName}.", userId, cancellationToken);
        return Result.Success;
    }

    public async Task<Result> RemoveAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await FindManagerAsync(userId, cancellationToken) is not { } manager)
        {
            return Result.Failure(NotYourManager);
        }

        var result = await accounts.RemoveAsync(userId, cancellationToken);
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, AuditActions.AccountRemoved, $"Removed the branch manager {manager.FullName} ({manager.Email}).", userId, cancellationToken);
        }

        return result;
    }

    public async Task<Result> ResendInviteAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await FindManagerAsync(userId, cancellationToken) is not { } manager)
        {
            return Result.Failure(NotYourManager);
        }

        var result = await accounts.ResendInviteAsync(userId, cancellationToken);
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, AuditActions.InviteResent, $"Sent the invite to {manager.FullName} ({manager.Email}) again.", userId, cancellationToken);
        }

        return result;
    }

    private const string NotYourManager = "That branch manager no longer exists. Refresh the page.";

    /// <returns>The account, only when the caller is the owner and it is a branch manager of the same client.</returns>
    private async Task<AdminAccountInfo?> FindManagerAsync(Guid userId, CancellationToken cancellationToken) =>
        clientContext.ClientId is { } clientId
        && await access.RequireOwnerAsync() is null
        && await accounts.FindAsync(userId, cancellationToken) is { Kind: AccountKind.BranchManager } account
        && account.ClientId == clientId
            ? account
            : null;

    private async Task<string?> CheckBranchesAsync(IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken)
    {
        if (branchIds.Count == 0)
        {
            return "Choose at least one branch.";
        }

        var known = (await store.ListAsync(cancellationToken)).Select(branch => branch.Id).ToHashSet();
        return branchIds.All(known.Contains) ? null : "One of the branches no longer exists. Refresh the page.";
    }
}
