using EllieAppointment.Domain;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Application.Catalog;

/// <summary>
/// The current client's branches, services, and staff, through the client's own data access (query filters and
/// row-level security), so nothing of another client can be read or linked.
/// </summary>
public interface ICatalogStore
{
    /// <returns>A read-only snapshot, or null without a current client.</returns>
    Task<LoadedCatalog?> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Loads the catalog, applies <paramref name="change"/>, and saves only if it succeeded.</summary>
    Task<Result> UpdateAsync(Func<ServiceCatalog, Result> change, CancellationToken cancellationToken);

    /// <returns>The storage key of the staff member's photo, or null when there is none (or no such staff member here).</returns>
    Task<string?> FindPhotoKeyAsync(Guid staffId, CancellationToken cancellationToken);
}

/// <param name="Catalog">The client's catalog.</param>
/// <param name="Currency">The client's currency, for showing prices.</param>
/// <param name="BusinessName">The client's name, for the public site and emails.</param>
/// <param name="TimeZone">The client's IANA time zone.</param>
public sealed record LoadedCatalog(ServiceCatalog Catalog, string Currency, string BusinessName, string TimeZone);
