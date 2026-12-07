namespace EllieAppointment.Domain.Availability;

/// <summary>Calendar days in the client's time zone, both ends included.</summary>
public readonly record struct DateRange
{
    public DateRange(DateOnly first, DateOnly last)
    {
        if (last < first)
        {
            throw new ArgumentException($"A date range cannot end ({last}) before it starts ({first}).", nameof(last));
        }

        First = first;
        Last = last;
    }

    public DateOnly First { get; }

    public DateOnly Last { get; }

    public int Days => Last.DayNumber - First.DayNumber + 1;

    public bool Contains(DateOnly date) => First <= date && date <= Last;

    public bool Overlaps(DateRange other) => First <= other.Last && other.First <= Last;
}
