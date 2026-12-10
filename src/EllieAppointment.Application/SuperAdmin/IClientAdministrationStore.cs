using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.SuperAdmin;

/// <summary>
/// Reads and saves clients for the super-admin, across all clients. The implementation uses system data access.
/// </summary>
public interface IClientAdministrationStore
{
    Task<IReadOnlyList<ClientSummary>> ListAsync(string? search, ClientStatus? status, CancellationToken cancellationToken);

    Task<ClientDetails?> GetAsync(Guid clientId, CancellationToken cancellationToken);

    Task<bool> IsSlugTakenAsync(string slug, CancellationToken cancellationToken);

    /// <returns>The client that has this hostname, verified or not, or null.</returns>
    Task<Guid?> FindHostnameOwnerAsync(string hostname, CancellationToken cancellationToken);

    /// <summary>Saves a new client with its default hostname, first branch, and site theme, in one transaction.</summary>
    /// <returns>A failure when the slug or hostname was taken in the meantime.</returns>
    Task<Result> AddAsync(Client client, ClientDomain defaultDomain, Branch firstBranch, ClientTheme theme, CancellationToken cancellationToken);

    /// <summary>Loads the client, applies <paramref name="change"/>, and saves only if it succeeded.</summary>
    /// <param name="clientId">The client to change.</param>
    /// <param name="change">Receives the client and how many branches and staff it has active.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    Task<Result> UpdateAsync(Guid clientId, Func<Client, ClientUsage, Result> change, CancellationToken cancellationToken);

    /// <returns>
    /// The client's name and saved theme, or <see cref="ClientTheme.Default"/> when none was saved; null when the
    /// client does not exist.
    /// </returns>
    Task<(string ClientName, ClientTheme Theme)?> GetThemeAsync(Guid clientId, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the client's theme (a new default one when none was saved), applies <paramref name="change"/>, and saves
    /// only if it succeeded.
    /// </summary>
    Task<Result> UpdateThemeAsync(Guid clientId, Func<ClientTheme, Result> change, CancellationToken cancellationToken);

    /// <summary>Loads the client's hostnames, applies <paramref name="change"/>, and saves only if it succeeded.</summary>
    /// <returns>A failure when a hostname was taken by another client in the meantime.</returns>
    Task<Result> UpdateDomainsAsync(Guid clientId, Func<ClientDomainSet, Result> change, CancellationToken cancellationToken);

    /// <summary>Flags every active client whose grace period ended (see <see cref="Client.FlagIfOverdue"/>).</summary>
    /// <returns>The clients flagged by this call; each client is flagged once until it is paid up.</returns>
    Task<IReadOnlyList<OverdueClient>> FlagOverdueAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed record ClientUsage(int ActiveBranches, int ActiveStaff);

public sealed record OverdueClient(Guid Id, string Name, DateOnly PaidUntil);

public sealed record ClientSummary(
    Guid Id,
    string Name,
    string Slug,
    ClientStatus Status,
    string? PrimaryHostname,
    int ActiveBranches,
    int BranchLimit,
    DateTimeOffset CreatedUtc,
    DateOnly PaidUntil,
    SubscriptionState Subscription);

public sealed record ClientDetails(
    Guid Id,
    string Name,
    string Slug,
    ClientStatus Status,
    string TimeZone,
    string Currency,
    int BranchLimit,
    int? StaffLimit,
    int ActiveStaff,
    DateTimeOffset CreatedUtc,
    DateOnly BillingAnchor,
    DateOnly PaidUntil,
    int GraceDays,
    SubscriptionState Subscription,
    IReadOnlyList<ClientDomainInfo> Domains,
    IReadOnlyList<BranchInfo> Branches,
    bool PostsEnabled,
    int? PostStorageMegabytes,
    long PostImageBytes,
    DateTimeOffset? CancelledUtc,
    DateTimeOffset? DataErasedUtc)
{
    /// <summary>When a cancelled client's data may be erased; null when it is not cancelled.</summary>
    public DateTimeOffset? DataErasableFromUtc => CancelledUtc?.AddDays(Client.DataKeptAfterCancelledDays);
}

public sealed record ClientDomainInfo(Guid Id, string Hostname, bool IsPrimary, bool IsVerified);

public sealed record BranchInfo(Guid Id, string Name, string Slug, bool IsActive);
