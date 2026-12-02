namespace EllieAppointment.Application.Hosting;

/// <summary>
/// Finds the client that owns a hostname. It runs before the client is known, so the implementation uses the
/// system database access and returns only the client ID and whether the client is active.
/// </summary>
public interface IClientHostLookup
{
    /// <param name="hostname">Already normalized by <see cref="Domain.Hostnames"/>.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The client, or null when no client has this hostname verified.</returns>
    Task<ClientHostMatch?> FindByVerifiedHostnameAsync(string hostname, CancellationToken cancellationToken);
}

/// <param name="ClientId">The client that owns the hostname.</param>
/// <param name="IsActive">False for a suspended or cancelled client, whose site shows "temporarily unavailable".</param>
public sealed record ClientHostMatch(Guid ClientId, bool IsActive);
