namespace EllieAppointment.Application.Hosting;

/// <summary>
/// Finds the client that owns a hostname. It runs before the client is known, so the implementation uses the
/// system database access, reads only the hostname table, and returns only the client ID.
/// </summary>
public interface IClientHostLookup
{
    /// <param name="hostname">Already normalized by <see cref="Domain.Hostnames"/>.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The client ID, or null when no client has this hostname verified.</returns>
    Task<Guid?> FindClientIdByVerifiedHostnameAsync(string hostname, CancellationToken cancellationToken);
}
