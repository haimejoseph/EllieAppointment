namespace EllieAppointment.Domain.Catalog;

/// <summary>
/// Something a customer can make an appointment for. It belongs to the client and is switched on per branch
/// (<see cref="BranchService"/>), with the same price and duration everywhere. The buffers are blocked time around
/// the appointment (cleaning, preparation) that the customer does not see.
/// </summary>
public sealed class Service : ClientOwnedEntity
{
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 2000;
    public const int MaxDurationMinutes = 12 * 60;
    public const int MaxBufferMinutes = 4 * 60;
    public const decimal MaxPrice = 10_000_000m;

    public Service(string name, int durationMinutes, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        Rename(name);
        SetDuration(durationMinutes);
        IsActive = true;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private Service()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Plain text shown to customers; line breaks are kept, markup is never rendered.</summary>
    public string? Description { get; private set; }

    public int DurationMinutes { get; private set; }

    /// <summary>Shown to customers in the client's currency; null when the price is not shown. Never charged online.</summary>
    public decimal? Price { get; private set; }

    public int BufferBeforeMinutes { get; private set; }

    public int BufferAfterMinutes { get; private set; }

    /// <summary>An inactive service is kept for history but offered nowhere.</summary>
    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    public static bool IsValidDescription(string? description) => description is null || description.Trim().Length <= MaxDescriptionLength;

    public static bool IsValidDuration(int minutes) => minutes is > 0 and <= MaxDurationMinutes;

    public static bool IsValidBuffer(int minutes) => minutes is >= 0 and <= MaxBufferMinutes;

    public static bool IsValidPrice(decimal? price) => price is null or (>= 0 and <= MaxPrice);

    public void Rename(string name)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"A service name is required, up to {MaxNameLength} characters.", nameof(name));
        }

        Name = name.Trim();
    }

    public void Describe(string? description)
    {
        if (!IsValidDescription(description))
        {
            throw new ArgumentException($"A description is at most {MaxDescriptionLength} characters.", nameof(description));
        }

        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    public void SetDuration(int minutes)
    {
        if (!IsValidDuration(minutes))
        {
            throw new ArgumentOutOfRangeException(nameof(minutes), minutes, $"A duration is 1 to {MaxDurationMinutes} minutes.");
        }

        DurationMinutes = minutes;
    }

    public void SetPrice(decimal? price)
    {
        if (!IsValidPrice(price))
        {
            throw new ArgumentOutOfRangeException(nameof(price), price, $"A price is 0 to {MaxPrice}.");
        }

        Price = price is { } value ? decimal.Round(value, 2) : null;
    }

    public void SetBuffers(int beforeMinutes, int afterMinutes)
    {
        if (!IsValidBuffer(beforeMinutes) || !IsValidBuffer(afterMinutes))
        {
            throw new ArgumentOutOfRangeException(nameof(beforeMinutes), $"Buffers are 0 to {MaxBufferMinutes} minutes.");
        }

        BufferBeforeMinutes = beforeMinutes;
        BufferAfterMinutes = afterMinutes;
    }

    /// <summary>Only <see cref="ServiceCatalog"/> changes it.</summary>
    internal void SetActive(bool isActive) => IsActive = isActive;
}
