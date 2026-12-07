using System.Globalization;
using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Web.Components.Admin.Hours;

/// <summary>One time range being typed, as text ("09:00", "24:00"); read when the form is saved.</summary>
public sealed class TimeRangeRow
{
    public string Start { get; set; } = "09:00";

    public string End { get; set; } = "17:00";

    public static TimeRangeRow From(TimeOfDayRange range) =>
        new() { Start = TimeOfDayRange.FormatClock(range.StartMinute), End = TimeOfDayRange.FormatClock(range.EndMinute) };

    /// <summary>Reads typed rows; overlaps are left to the handler, which explains them.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="where">Put before the error, such as "Monday: ".</param>
    /// <param name="ranges">The ranges read.</param>
    /// <param name="error">What is wrong, in words.</param>
    public static bool TryRead(IEnumerable<TimeRangeRow> rows, string where, out List<TimeOfDayRange> ranges, out string? error)
    {
        ranges = [];
        error = null;
        foreach (var row in rows)
        {
            if (!TimeOfDayRange.TryParseClock(row.Start, out var start) || !TimeOfDayRange.TryParseClock(row.End, out var end))
            {
                error = $"{where}write times like 09:00 or 17:30.";
                return false;
            }

            if (!TimeOfDayRange.IsValid(start, end))
            {
                error = $"{where}{row.Start} to {row.End} must end after it starts. Use 24:00 for midnight.";
                return false;
            }

            ranges.Add(new TimeOfDayRange(start, end));
        }

        return true;
    }
}

/// <summary>A week of time ranges being edited, Monday first.</summary>
public sealed class WeeklyHoursForm
{
    public IReadOnlyDictionary<DayOfWeek, List<TimeRangeRow>> Days { get; } =
        WeeklyHours.Week.ToDictionary(day => day, _ => new List<TimeRangeRow>());

    public bool IsEmpty => Days.Values.All(rows => rows.Count == 0);

    public static WeeklyHoursForm From(IEnumerable<WeeklyRange> ranges)
    {
        var form = new WeeklyHoursForm();
        foreach (var range in ranges)
        {
            form.Days[range.Day].Add(TimeRangeRow.From(range.Time));
        }

        return form;
    }

    public void Add(DayOfWeek day)
    {
        var rows = Days[day];
        rows.Add(rows.Count == 0 ? new TimeRangeRow() : new TimeRangeRow { Start = rows[^1].End, End = rows[^1].End });
    }

    /// <summary>Gives Tuesday to Friday the same ranges as Monday.</summary>
    public void CopyMondayToWeekdays()
    {
        foreach (var day in new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
        {
            Days[day].Clear();
            Days[day].AddRange(Days[DayOfWeek.Monday].Select(row => new TimeRangeRow { Start = row.Start, End = row.End }));
        }
    }

    public bool TryRead(out IReadOnlyList<WeeklyRange> ranges, out string? error)
    {
        var read = new List<WeeklyRange>();
        ranges = read;
        foreach (var (day, rows) in Days)
        {
            if (!TimeRangeRow.TryRead(rows, $"{day}: ", out var times, out error))
            {
                return false;
            }

            read.AddRange(times.Select(time => new WeeklyRange(day, time)));
        }

        error = null;
        return true;
    }
}

/// <summary>Dates and times as the admin pages show them, on the client's clock.</summary>
public static class ScheduleDisplay
{
    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    public static string Date(DateOnly date) => date.ToString("ddd d MMM yyyy", _culture);

    public static string Dates(DateOnly first, DateOnly last) => first == last ? Date(first) : $"{Date(first)} to {Date(last)}";

    public static string Hours(IEnumerable<TimeOfDayRange> ranges) => string.Join(", ", ranges);

    /// <summary>"Tue 8 Dec 2026, 12:00 to 13:30", or whole days when both ends are at midnight.</summary>
    public static string Block(TimeBlockView block)
    {
        var startDate = DateOnly.FromDateTime(block.Start);
        var endDate = DateOnly.FromDateTime(block.End);
        if (block.Start.TimeOfDay == TimeSpan.Zero && block.End.TimeOfDay == TimeSpan.Zero)
        {
            return $"{Dates(startDate, endDate.AddDays(-1))} (whole day{(endDate.DayNumber - startDate.DayNumber > 1 ? "s" : "")})";
        }

        return startDate == endDate
            ? $"{Date(startDate)}, {block.Start:HH:mm} to {block.End:HH:mm}"
            : $"{Date(startDate)} {block.Start:HH:mm} to {Date(endDate)} {block.End:HH:mm}";
    }

    public static string Summary(IReadOnlyList<WeeklyRange> hours) =>
        hours.Count == 0
            ? "no hours"
            : string.Join("; ", hours.GroupBy(range => range.Day).Select(day => $"{day.Key.ToString()[..3]} {string.Join(", ", day.Select(range => range.Time))}"));
}
