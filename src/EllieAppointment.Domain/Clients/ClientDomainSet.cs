namespace EllieAppointment.Domain.Clients;

/// <summary>
/// All hostnames of one client, changed together so the rules hold: at most one primary hostname, the primary is
/// verified (it is the address used in links and emails), and the primary cannot be removed, only replaced.
/// Uniqueness across clients is checked by the caller and by the database.
/// </summary>
public sealed class ClientDomainSet
{
    private readonly List<ClientDomain> _domains;
    private readonly List<ClientDomain> _added = [];
    private readonly List<ClientDomain> _removed = [];

    public ClientDomainSet(Guid clientId, IEnumerable<ClientDomain> domains)
    {
        ClientId = clientId;
        _domains = domains.ToList();

        if (_domains.Any(domain => domain.ClientId != clientId))
        {
            throw new ArgumentException("Every hostname in the set must belong to the client.", nameof(domains));
        }
    }

    public Guid ClientId { get; }

    public IReadOnlyList<ClientDomain> Domains => _domains;

    /// <summary>New hostnames, to be saved.</summary>
    public IReadOnlyList<ClientDomain> Added => _added;

    /// <summary>Removed hostnames, to be deleted.</summary>
    public IReadOnlyList<ClientDomain> Removed => _removed;

    /// <summary>Adds an unverified hostname, such as the client's own domain before its DNS is checked.</summary>
    public Result<ClientDomain> Add(string hostname, DateTimeOffset now)
    {
        if (!Hostnames.TryNormalize(hostname, out var normalized))
        {
            return Result.Failure<ClientDomain>($"'{hostname}' is not a valid hostname.");
        }

        if (_domains.Any(domain => domain.Hostname == normalized))
        {
            return Result.Failure<ClientDomain>($"{normalized} is already one of this client's hostnames.");
        }

        var domain = new ClientDomain(normalized, now, isPrimary: false, isVerified: false);
        domain.AssignToClient(ClientId);
        _domains.Add(domain);
        _added.Add(domain);
        return Result.Of(domain);
    }

    public Result Verify(Guid domainId)
    {
        if (Find(domainId) is not { } domain)
        {
            return NotFound();
        }

        domain.Verify();
        return Result.Success;
    }

    public Result MakePrimary(Guid domainId)
    {
        if (Find(domainId) is not { } domain)
        {
            return NotFound();
        }

        if (!domain.IsVerified)
        {
            return Result.Failure($"Verify {domain.Hostname} before making it the main address.");
        }

        foreach (var other in _domains)
        {
            other.SetPrimary(other == domain);
        }

        return Result.Success;
    }

    public Result Remove(Guid domainId)
    {
        if (Find(domainId) is not { } domain)
        {
            return NotFound();
        }

        if (domain.IsPrimary)
        {
            return Result.Failure($"{domain.Hostname} is the main address. Make another hostname the main address first.");
        }

        _domains.Remove(domain);
        if (!_added.Remove(domain))
        {
            _removed.Add(domain);
        }

        return Result.Success;
    }

    private ClientDomain? Find(Guid domainId) => _domains.SingleOrDefault(domain => domain.Id == domainId);

    private static Result NotFound() => Result.Failure("That hostname no longer exists. Refresh the page.");
}
