using System.Globalization;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

/// <summary>Short ways to write times in tests: "09:00", "09:00-17:00", a time on a date in a zone.</summary>
internal static class Clock
{
    public static readonly TimeZoneInfo Manila = LocalTimes.Zone("Asia/Manila");

    /// <summary>A zone with daylight saving, as a sanity check: clocks jump on 8 March 2026 and fall back on 1 November 2026.</summary>
    public static readonly TimeZoneInfo NewYork = LocalTimes.Zone("America/New_York");

    public static readonly DayOfWeek[] Weekdays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public static readonly DayOfWeek[] EveryDay = [.. Weekdays, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static int Minute(string clock) =>
        TimeOfDayRange.TryParseClock(clock, out var minute) ? minute : throw new FormatException(clock);

    public static TimeOfDayRange Range(string text) => text.Split('-') is [var start, var end] ? TimeOfDayRange.Parse(start, end) : throw new FormatException(text);

    public static WeeklyHours Weekly(IEnumerable<DayOfWeek> days, params string[] ranges) =>
        WeeklyHours.From(days.SelectMany(day => ranges.Select(range => new WeeklyRange(day, Range(range)))));

    public static DateTimeOffset At(TimeZoneInfo zone, DateOnly date, string clock) => LocalTimes.ToUtc(zone, date, Minute(clock));

    public static DateTimeOffset Utc(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    public static DateTime Local(DateOnly date, string clock) => date.ToDateTime(TimeOnly.MinValue).AddMinutes(Minute(clock));

    public static InstantRange During(TimeZoneInfo zone, DateOnly date, string range)
    {
        var time = Range(range);
        return new InstantRange(LocalTimes.ToUtc(zone, date, time.StartMinute), LocalTimes.ToUtc(zone, date, time.EndMinute));
    }

    /// <summary>"09:00", "09:30", ... up to and including <paramref name="last"/>.</summary>
    public static List<string> Every(int minutes, string first, string last) =>
        Enumerable.Range(0, ((Minute(last) - Minute(first)) / minutes) + 1)
            .Select(step => TimeOfDayRange.FormatClock(Minute(first) + (step * minutes)))
            .ToList();
}
