using System.Globalization;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <param name="Appointment">The appointment shown.</param>
/// <param name="Top">Pixels from the top of the grid.</param>
/// <param name="Height">Pixels tall.</param>
/// <param name="Left">Percent of the column from the left, when appointments in the column overlap.</param>
/// <param name="Width">Percent of the column wide.</param>
public sealed record CalendarBlock(AppointmentView Appointment, double Top, double Height, double Left, double Width);

/// <param name="Title">A staff member's name, or a date.</param>
/// <param name="IsToday">Whether the column is today.</param>
/// <param name="Open">The branch's open stretches, in pixels (top, height).</param>
/// <param name="Blocks">The appointments.</param>
public sealed record CalendarColumn(string Title, bool IsToday, IReadOnlyList<(double Top, double Height)> Open, IReadOnlyList<CalendarBlock> Blocks);

/// <param name="FirstHour">The hour at the top.</param>
/// <param name="LastHour">The hour at the bottom.</param>
/// <param name="Columns">One per staff member (a day) or per date (a week).</param>
public sealed record CalendarGrid(int FirstHour, int LastHour, IReadOnlyList<CalendarColumn> Columns)
{
    public double Height => (LastHour - FirstHour) * 60 * CalendarLayout.PixelsPerMinute;

    public IEnumerable<int> Hours => Enumerable.Range(FirstHour, LastHour - FirstHour);
}

/// <summary>
/// Places appointments on a time grid: one column per staff member for a day, or per date for a week. The grid
/// spans the branch's hours and every appointment shown; appointments that overlap in a column share its width.
/// </summary>
public static class CalendarLayout
{
    public const double PixelsPerMinute = 1;
    private const double MinimumBlockHeight = 22;
    private const int DefaultFirstHour = 8;
    private const int DefaultLastHour = 18;

    public static CalendarGrid Day(CalendarView view, DateOnly date) => Build(
        view,
        [date],
        view.Staff.Select(member => (member.Name, date, (Func<AppointmentView, bool>)(appointment => appointment.StaffId == member.Id))).ToList());

    public static CalendarGrid Week(CalendarView view, DateOnly monday)
    {
        var dates = Enumerable.Range(0, 7).Select(monday.AddDays).ToList();
        return Build(
            view,
            dates,
            dates.Select(date => (date.ToString("ddd d MMM", CultureInfo.InvariantCulture), date, (Func<AppointmentView, bool>)(_ => true))).ToList());
    }

    /// <summary>The Monday of the week the date is in.</summary>
    public static DateOnly WeekOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static CalendarGrid Build(CalendarView view, IReadOnlyList<DateOnly> dates, IReadOnlyList<(string Title, DateOnly Date, Func<AppointmentView, bool> Shows)> columns)
    {
        var shown = view.Appointments.Where(appointment => dates.Contains(DateOnly.FromDateTime(appointment.LocalStart))).ToList();
        var minutes = shown.SelectMany(appointment => new[] { StartMinute(appointment), EndMinute(appointment) })
            .Concat(dates.SelectMany(date => OpenOn(view, date)).SelectMany(range => new[] { range.StartMinute, range.EndMinute }))
            .ToList();
        var first = minutes.Count == 0 ? DefaultFirstHour : minutes.Min() / 60;
        var last = minutes.Count == 0 ? DefaultLastHour : (minutes.Max() + 59) / 60;
        if (last <= first)
        {
            last = Math.Min(24, first + 1);
        }

        var top = first * 60;
        return new CalendarGrid(first, last, columns.Select(column => new CalendarColumn(
                column.Title,
                column.Date == view.Today && dates.Count > 1,
                OpenOn(view, column.Date).Select(range => ((range.StartMinute - top) * PixelsPerMinute, range.Minutes * PixelsPerMinute)).ToList(),
                Blocks(shown.Where(appointment => DateOnly.FromDateTime(appointment.LocalStart) == column.Date && column.Shows(appointment)), top)))
            .ToList());
    }

    private static IReadOnlyList<CalendarBlock> Blocks(IEnumerable<AppointmentView> appointments, int topMinute)
    {
        var ordered = appointments.OrderBy(StartMinute).ThenBy(appointment => appointment.StaffName).ToList();
        var laneEnds = new List<int>();
        var lanes = new List<int>();
        foreach (var appointment in ordered)
        {
            var lane = laneEnds.FindIndex(end => end <= StartMinute(appointment));
            if (lane < 0)
            {
                lane = laneEnds.Count;
                laneEnds.Add(0);
            }

            laneEnds[lane] = EndMinute(appointment);
            lanes.Add(lane);
        }

        var width = 100.0 / Math.Max(1, laneEnds.Count);
        return ordered.Select((appointment, index) => new CalendarBlock(
                appointment,
                (StartMinute(appointment) - topMinute) * PixelsPerMinute,
                Math.Max(MinimumBlockHeight, (EndMinute(appointment) - StartMinute(appointment)) * PixelsPerMinute),
                lanes[index] * width,
                width))
            .ToList();
    }

    private static IReadOnlyList<TimeOfDayRange> OpenOn(CalendarView view, DateOnly date) =>
        view.OpenHours.TryGetValue(date, out var hours) ? hours : [];

    private static int StartMinute(AppointmentView appointment) => (int)appointment.LocalStart.TimeOfDay.TotalMinutes;

    /// <summary>An appointment that runs past midnight is cut at the end of its first day.</summary>
    private static int EndMinute(AppointmentView appointment) =>
        appointment.LocalEnd.Date > appointment.LocalStart.Date ? TimeOfDayRange.MinutesPerDay : (int)appointment.LocalEnd.TimeOfDay.TotalMinutes;
}
