using EllieAppointment.Domain;

namespace EllieAppointment.Application.Hosting;

/// <summary>
/// The product's own addresses. Every other hostname must belong to a client.
/// </summary>
public sealed record HostSettings
{
    public HostSettings(string rootDomain, string adminHost)
    {
        RootDomain = Hostnames.Normalize(rootDomain);
        AdminHost = Hostnames.Normalize(adminHost);
    }

    /// <summary>The product domain (<c>localhost</c> locally), which serves the product page.</summary>
    public string RootDomain { get; }

    /// <summary>The central address where owners, branch managers, and the super-admin sign in.</summary>
    public string AdminHost { get; }
}
