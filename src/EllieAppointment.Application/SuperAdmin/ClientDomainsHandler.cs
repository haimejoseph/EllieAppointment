using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain;

namespace EllieAppointment.Application.SuperAdmin;

/// <summary>
/// The super-admin manages a client's hostnames: adds the client's own domain (unverified), verifies it after
/// checking its DNS, makes it the main address, or removes one.
/// </summary>
public sealed class ClientDomainsHandler(IClientAdministrationStore store, HostSettings hosts, TimeProvider timeProvider)
{
    public async Task<Result> AddAsync(Guid clientId, string hostname, CancellationToken cancellationToken)
    {
        if (!Hostnames.TryNormalize(hostname, out var normalized) || !normalized.Contains('.'))
        {
            return Result.Failure("Enter a domain such as bellasalon.com or book.bellasalon.com, without http:// or a path.");
        }

        if (normalized == hosts.RootDomain || normalized.EndsWith($".{hosts.RootDomain}", StringComparison.Ordinal) || normalized == hosts.AdminHost)
        {
            return Result.Failure("Addresses on the product's own domain come from the client's subdomain and cannot be added here.");
        }

        var owner = await store.FindHostnameOwnerAsync(normalized, cancellationToken);
        if (owner is not null && owner != clientId)
        {
            return Result.Failure($"{normalized} is already used by another client.");
        }

        var now = timeProvider.GetUtcNow();
        return await store.UpdateDomainsAsync(clientId, domains => domains.Add(normalized, now), cancellationToken);
    }

    public Task<Result> VerifyAsync(Guid clientId, Guid domainId, CancellationToken cancellationToken) =>
        store.UpdateDomainsAsync(clientId, domains => domains.Verify(domainId), cancellationToken);

    public Task<Result> MakePrimaryAsync(Guid clientId, Guid domainId, CancellationToken cancellationToken) =>
        store.UpdateDomainsAsync(clientId, domains => domains.MakePrimary(domainId), cancellationToken);

    public Task<Result> RemoveAsync(Guid clientId, Guid domainId, CancellationToken cancellationToken) =>
        store.UpdateDomainsAsync(clientId, domains => domains.Remove(domainId), cancellationToken);
}
