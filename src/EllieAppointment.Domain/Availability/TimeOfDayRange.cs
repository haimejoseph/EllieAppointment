using System.Globalization;

namespace EllieAppointment.Domain.Availability;

/// <summary>
/// Clock time within one day, in minutes from midnight, end excluded. The end may be 24:00 (midnight at the end of
/// the day). A range never crosses midnight: a late shift is entered as two ranges on consecutive days, which the slot
/// engine joins again.
/// </summary>
public readonly record struct TimeOfDayRange
{
    public const int MinutesPerDay = 24 * 60;

    public TimeOfDayRange(int startMinute, int endMinute)
    {
        if (!IsValid(startMinute, endMinute))
        {
            throw new ArgumentOutOfRangeException(nameof(startMinute), $"A time range runs from 00:00 to 24:00 at most and ends after it starts ({startMinute}-{endMinute}).");
        }

        StartMinute = startMinute;
        EndMinute = endMinute;
    }

    public int StartMinute { get; }

    public int EndMinute { get; }

    public int Minutes => EndMinute - StartMinute;

    public static bool IsValid(int startMinute, int endMinute) => startMinute >= 0 && endMinute <= MinutesPerDay && startMinute < endMinute;

    public static TimeOfDayRange Parse(string start, string end) =>
        TryParseClock(start, out var startMinute) && TryParseClock(end, out var endMinute) && IsValid(startMinute, endMinute)
            ? new TimeOfDayRange(startMinute, endMinute)
            : throw new FormatException($"'{start}-{end}' is not a time range.");

    public bool Overlaps(TimeOfDayRange other) => StartMinute < other.EndMinute && other.StartMinute < EndMinute;

    /// <returns>Two of the ranges that overlap, or null when none do.</returns>
    public static (TimeOfDayRange First, TimeOfDayRange Second)? FirstOverlap(IEnumerable<TimeOfDayRange> ranges)
    {
        // Sorted by start, any overlap shows up between neighbours.
        var sorted = ranges.OrderBy(range => range.StartMinute).ToList();
        for (var index = 1; index < sorted.Count; index++)
        {
            if (sorted[index - 1].Overlaps(sorted[index]))
            {
                return (sorted[index - 1], sorted[index]);
            }
        }

        return null;
    }

    /// <summary>Reads "9:00", "09:30", or "24:00" (midnight at the end of the day).</summary>
    public static bool TryParseClock(string? text, out int minuteOfDay)
    {
        minuteOfDay = 0;
        var parts = text?.Trim().Split(':');
        if (parts is not [var hoursText, var minutesText]
            || minutesText.Length != 2
            || !int.TryParse(hoursText, NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(minutesText, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || minutes > 59)
        {
            return false;
        }

        minuteOfDay = (hours * 60) + minutes;
        return minuteOfDay <= MinutesPerDay;
    }

    /// <summary>"09:00"; the end of the day is "24:00".</summary>
    public static string FormatClock(int minuteOfDay) =>
        string.Create(CultureInfo.InvariantCulture, $"{minuteOfDay / 60:00}:{minuteOfDay % 60:00}");

    public override string ToString() => $"{FormatClock(StartMinute)}-{FormatClock(EndMinute)}";
}
