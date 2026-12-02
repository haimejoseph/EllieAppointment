using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.SuperAdmin;

/// <summary>
/// The super-admin manages a client's hostnames: adds the client's own domain (unverified), verifies it after
/// checking its DNS, makes it the main address, or removes one.
/// </summary>
public sealed class ClientDomainsHandler(IClientAdministrationStore store, HostSettings hosts, IAuditLog audit, TimeProvider timeProvider)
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
        Guid? addedId = null;
        var result = await store.UpdateDomainsAsync(clientId, domains =>
        {
            var added = domains.Add(normalized, now);
            addedId = added.Value?.Id;
            return added;
        }, cancellationToken);

        return await AuditedAsync(result, clientId, AuditActions.DomainAdded, $"Added the hostname {normalized} (not verified yet).", addedId, cancellationToken);
    }

    public Task<Result> VerifyAsync(Guid clientId, Guid domainId, CancellationToken cancellationToken) =>
        ChangeAsync(clientId, domainId, (domains, id) => domains.Verify(id), AuditActions.DomainVerified, "Marked {0} as verified.", cancellationToken);

    public Task<Result> MakePrimaryAsync(Guid clientId, Guid domainId, CancellationToken cancellationToken) =>
        ChangeAsync(clientId, domainId, (domains, id) => domains.MakePrimary(id), AuditActions.DomainMadePrimary, "Made {0} the main address.", cancellationToken);

    public Task<Result> RemoveAsync(Guid clientId, Guid domainId, CancellationToken cancellationToken) =>
        ChangeAsync(clientId, domainId, (domains, id) => domains.Remove(id), AuditActions.DomainRemoved, "Removed the hostname {0}.", cancellationToken);

    private async Task<Result> ChangeAsync(
        Guid clientId,
        Guid domainId,
        Func<ClientDomainSet, Guid, Result> change,
        string action,
        string summaryFormat,
        CancellationToken cancellationToken)
    {
        string? hostname = null;
        var result = await store.UpdateDomainsAsync(clientId, domains =>
        {
            hostname = domains.Domains.SingleOrDefault(domain => domain.Id == domainId)?.Hostname;
            return change(domains, domainId);
        }, cancellationToken);

        return await AuditedAsync(result, clientId, action, string.Format(System.Globalization.CultureInfo.InvariantCulture, summaryFormat, hostname), domainId, cancellationToken);
    }

    private async Task<Result> AuditedAsync(Result result, Guid clientId, string action, string summary, Guid? targetId, CancellationToken cancellationToken)
    {
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientId, action, summary, targetId, cancellationToken);
        }

        return result;
    }
}
