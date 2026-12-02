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

    public Client(string name, string slug, DateTimeOffset createdUtc, string timeZone = DefaultTimeZone, string currency = DefaultCurrency)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
        {
            throw new ArgumentException($"A client name is required, up to {MaxNameLength} characters.", nameof(name));
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone) || !zone.HasIanaId)
        {
            throw new ArgumentException($"'{timeZone}' is not an IANA time zone (for example {DefaultTimeZone}).", nameof(timeZone));
        }

        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentException($"'{currency}' is not a three-letter currency code (for example {DefaultCurrency}).", nameof(currency));
        }

        Id = Guid.CreateVersion7(createdUtc);
        Name = name.Trim();
        Slug = Slugs.EnsureValid(slug, nameof(slug));
        TimeZone = timeZone;
        Currency = currency;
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

    public DateTimeOffset CreatedUtc { get; private set; }
}
