using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;

namespace EllieAppointment.Application.ClientAdmin;

/// <summary>
/// Which branches the signed-in admin may work with: every branch for the owner, only the assigned ones for a
/// branch manager. Row-level security separates clients, not branches, so every branch-scoped use case asks here.
/// </summary>
public sealed class BranchAccess(ICurrentAdmin currentAdmin, IBranchStore store)
{
    public async Task<IReadOnlyList<BranchDetails>> VisibleBranchesAsync(CancellationToken cancellationToken)
    {
        if (await currentAdmin.GetAsync() is not { } admin)
        {
            return [];
        }

        var branches = await store.ListAsync(cancellationToken);
        if (admin.Kind == AccountKind.Owner)
        {
            return branches;
        }

        if (admin.Kind != AccountKind.BranchManager)
        {
            return [];
        }

        var assigned = (await store.ListAssignmentsAsync(cancellationToken))
            .Where(assignment => assignment.UserId == admin.UserId)
            .Select(assignment => assignment.BranchId)
            .ToHashSet();
        return branches.Where(branch => assigned.Contains(branch.Id)).ToList();
    }

    public async Task<bool> CanUseBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        (await VisibleBranchesAsync(cancellationToken)).Any(branch => branch.Id == branchId);

    /// <returns>Null for the owner, otherwise why the action is refused.</returns>
    public async Task<string?> RequireOwnerAsync() =>
        (await currentAdmin.GetAsync())?.Kind == AccountKind.Owner ? null : "Only the business owner can do this.";
}
