namespace EllieAppointment.Domain.Availability;

/// <param name="Day">The day of the week.</param>
/// <param name="Time">The clock time on that day.</param>
public sealed record WeeklyRange(DayOfWeek Day, TimeOfDayRange Time);

/// <summary>
/// Hours that repeat every week: any number of ranges a day (a split shift is two), none for a day off. Ranges of one
/// day never overlap; touching ranges (09:00-12:00 and 12:00-15:00) are allowed.
/// </summary>
public sealed class WeeklyHours
{
    /// <summary>Monday first, the order people read a week in.</summary>
    public static readonly IReadOnlyList<DayOfWeek> Week =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    /// <summary>More than enough for any real schedule; stops a runaway form.</summary>
    public const int MaxRangesPerDay = 6;

    private WeeklyHours(IReadOnlyList<WeeklyRange> ranges) => Ranges = ranges;

    public static WeeklyHours None { get; } = new([]);

    /// <summary>Sorted by day (Monday first) and start time.</summary>
    public IReadOnlyList<WeeklyRange> Ranges { get; }

    public bool IsEmpty => Ranges.Count == 0;

    public static Result<WeeklyHours> Create(IEnumerable<WeeklyRange> ranges)
    {
        var sorted = ranges
            .OrderBy(range => DayIndex(range.Day))
            .ThenBy(range => range.Time.StartMinute)
            .ToList();

        foreach (var day in sorted.GroupBy(range => range.Day))
        {
            var times = day.Select(range => range.Time).ToList();
            if (times.Count > MaxRangesPerDay)
            {
                return Result.Failure<WeeklyHours>($"{day.Key} has more than {MaxRangesPerDay} time ranges.");
            }

            if (TimeOfDayRange.FirstOverlap(times) is { } overlap)
            {
                return Result.Failure<WeeklyHours>($"On {day.Key}, {overlap.First} and {overlap.Second} overlap.");
            }
        }

        return Result.Of(new WeeklyHours(sorted));
    }

    /// <summary>For ranges that were valid when saved.</summary>
    public static WeeklyHours From(IEnumerable<WeeklyRange> ranges)
    {
        var created = Create(ranges);
        return created.Value ?? throw new ArgumentException(created.Error, nameof(ranges));
    }

    /// <summary>Monday 0 to Sunday 6.</summary>
    public static int DayIndex(DayOfWeek day) => ((int)day + 6) % 7;

    public IReadOnlyList<TimeOfDayRange> On(DayOfWeek day) => Ranges.Where(range => range.Day == day).Select(range => range.Time).ToList();
}
