namespace EllieAppointment.Domain.Clients;

/// <summary>
/// A hostname that serves a client's public pages, such as <c>demo1.yourapp.com</c> or the client's own domain.
/// A hostname belongs to one client only. Only verified hostnames are served; the default subdomain is created
/// verified, and a custom domain is verified by the super-admin after checking its DNS.
/// </summary>
public sealed class ClientDomain : ClientOwnedEntity
{
    public ClientDomain(string hostname, DateTimeOffset createdUtc, bool isPrimary, bool isVerified)
    {
        Id = Guid.CreateVersion7(createdUtc);
        Hostname = Hostnames.Normalize(hostname);
        IsPrimary = isPrimary;
        IsVerified = isVerified;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private ClientDomain()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Normalized by <see cref="Hostnames"/>, so lookups compare exact strings.</summary>
    public string Hostname { get; private set; } = null!;

    /// <summary>The address used in links and emails. At most one per client.</summary>
    public bool IsPrimary { get; private set; }

    public bool IsVerified { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>The super-admin checked the DNS; from now on the hostname serves the client's site.</summary>
    public void Verify() => IsVerified = true;

    /// <summary>Only <see cref="ClientDomainSet"/> changes this, so a client keeps at most one primary hostname.</summary>
    internal void SetPrimary(bool isPrimary) => IsPrimary = isPrimary;
}
