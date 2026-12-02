using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;

namespace EllieAppointment.Application.ClientAdmin;

/// <summary>
/// The current client's branches and branch manager assignments, through the client's own data access: the client
/// comes from the signed-in user, and row-level security keeps every other client's rows out of reach.
/// </summary>
public interface IBranchStore
{
    Task<IReadOnlyList<BranchDetails>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The business name, for invite emails.</summary>
    Task<string> ClientNameAsync(CancellationToken cancellationToken);

    /// <summary>Loads the client's branches and branch limit, applies <paramref name="change"/>, saves only if it succeeded.</summary>
    Task<Result> UpdateAsync(Func<ClientBranches, Result> change, CancellationToken cancellationToken);

    Task<IReadOnlyList<ManagerAssignment>> ListAssignmentsAsync(CancellationToken cancellationToken);

    /// <summary>Replaces the branches a manager may work with.</summary>
    Task SetManagerBranchesAsync(Guid userId, IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken);
}

public sealed record BranchDetails(
    Guid Id,
    string Name,
    string Slug,
    string? AddressLine,
    string? City,
    string? Province,
    string? PostalCode,
    string? Phone,
    string? Email,
    bool IsActive);

public sealed record ManagerAssignment(Guid UserId, Guid BranchId);
