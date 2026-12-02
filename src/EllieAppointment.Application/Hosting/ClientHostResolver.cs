using EllieAppointment.Domain;

namespace EllieAppointment.Application.Hosting;

/// <summary>
/// Decides what a request host is: the admin address, the product domain, one client's site, or unknown.
/// The product's own addresses win over the hostname table, so no client can take them over.
/// </summary>
public sealed class ClientHostResolver(HostSettings settings, IClientHostLookup lookup)
{
    /// <param name="host">The request host without its port.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<HostResolution> ResolveAsync(string? host, CancellationToken cancellationToken)
    {
        if (!Hostnames.TryNormalize(host, out var hostname))
        {
            return HostResolution.Unknown;
        }

        if (hostname == settings.AdminHost)
        {
            return HostResolution.Admin;
        }

        if (hostname == settings.RootDomain || hostname == $"www.{settings.RootDomain}")
        {
            return HostResolution.Platform;
        }

        var match = await lookup.FindByVerifiedHostnameAsync(hostname, cancellationToken);
        return match is null ? HostResolution.Unknown : HostResolution.ForClient(match.ClientId, match.IsActive);
    }
}
