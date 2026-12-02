namespace EllieAppointment.Domain.Clients;

/// <summary>
/// A paying business. The client itself is the isolation boundary: its <see cref="Id"/> is the
/// <c>ClientId</c> on every client-owned row.
/// </summary>
public sealed class Client
{
    public const string DefaultTimeZone = "Asia/Manila";
    public const string DefaultCurrency = "PHP";
    public const int MaxNameLength = 200;
    public const int MaxBranchLimit = 1000;

    public Client(string name, string slug, DateTimeOffset createdUtc, string timeZone = DefaultTimeZone, string currency = DefaultCurrency, int branchLimit = 1)
    {
        Id = Guid.CreateVersion7(createdUtc);
        Slug = Slugs.EnsureValid(slug, nameof(slug));
        Rename(name);
        ChangeRegion(timeZone, currency);
        SetBranchLimit(branchLimit);
        Status = ClientStatus.Active;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private Client()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Unique across clients; the default subdomain is built from it.</summary>
    public string Slug { get; private set; } = null!;

    /// <summary>IANA time zone ID. Appointment rules use it; storage stays in UTC.</summary>
    public string TimeZone { get; private set; } = null!;

    /// <summary>ISO 4217 code, used to display prices.</summary>
    public string Currency { get; private set; } = null!;

    public ClientStatus Status { get; private set; }

    /// <summary>How many active branches the client's plan allows; set by the super-admin.</summary>
    public int BranchLimit { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    public static bool IsValidTimeZone(string? timeZone) =>
        timeZone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone) && zone.HasIanaId;

    public static bool IsValidCurrency(string? currency) => currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper);

    public static bool IsValidBranchLimit(int branchLimit) => branchLimit is >= 1 and <= MaxBranchLimit;

    public void Rename(string name)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"A client name is required, up to {MaxNameLength} characters.", nameof(name));
        }

        Name = name.Trim();
    }

    public void ChangeRegion(string timeZone, string currency)
    {
        if (!IsValidTimeZone(timeZone))
        {
            throw new ArgumentException($"'{timeZone}' is not an IANA time zone (for example {DefaultTimeZone}).", nameof(timeZone));
        }

        if (!IsValidCurrency(currency))
        {
            throw new ArgumentException($"'{currency}' is not a three-letter currency code (for example {DefaultCurrency}).", nameof(currency));
        }

        TimeZone = timeZone;
        Currency = currency;
    }

    public void SetBranchLimit(int branchLimit)
    {
        if (!IsValidBranchLimit(branchLimit))
        {
            throw new ArgumentException($"The branch limit must be between 1 and {MaxBranchLimit}.", nameof(branchLimit));
        }

        BranchLimit = branchLimit;
    }

    /// <summary>
    /// Active and suspended clients can be cancelled; suspended and cancelled clients can be made active again.
    /// Data is never deleted by a status change.
    /// </summary>
    public Result ChangeStatus(ClientStatus newStatus)
    {
        var allowed = (Status, newStatus) switch
        {
            (ClientStatus.Active, ClientStatus.Suspended) => true,
            (ClientStatus.Active or ClientStatus.Suspended, ClientStatus.Cancelled) => true,
            (ClientStatus.Suspended or ClientStatus.Cancelled, ClientStatus.Active) => true,
            _ => false,
        };

        if (!allowed)
        {
            return Result.Failure($"A client that is {Status.ToString().ToLowerInvariant()} cannot become {newStatus.ToString().ToLowerInvariant()}.");
        }

        Status = newStatus;
        return Result.Success;
    }
}
