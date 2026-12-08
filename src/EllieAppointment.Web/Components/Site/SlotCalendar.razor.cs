using System.Globalization;
using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Web.Components.Site.Pages;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>
/// A month calendar where only dates with free times are links, and the chosen date's free start times. Plain links,
/// no script: <c>?month=2026-12</c> on <see cref="BasePath"/> picks the month, <c>&amp;date=2026-12-08</c> the date.
/// </summary>
public partial class SlotCalendar
{
    private static readonly string[] _weekDays = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

    private Dictionary<DateOnly, List<AvailableSlot>> _slotsByDate = [];
    private DateOnly? _selected;
    private DateOnly? _previousMonth;
    private DateOnly? _nextMonth;

    [Parameter, EditorRequired]
    public MonthSlots Month { get; set; } = default!;

    /// <summary>The date asked for; the first date with free times when null.</summary>
    [Parameter]
    public DateOnly? WantedDate { get; set; }

    /// <summary>The page's own path, without a query.</summary>
    [Parameter, EditorRequired]
    public string BasePath { get; set; } = "";

    /// <summary>Where a free start time leads.</summary>
    [Parameter, EditorRequired]
    public Func<DateTime, string> TimeHref { get; set; } = default!;

    private string MonthTitle => Month.Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>The month's dates in Monday-first weeks, with null for the blanks before the first day.</summary>
    private IEnumerable<DateOnly?> CalendarDates
    {
        get
        {
            var first = Month.Month;
            var blanks = ((int)first.DayOfWeek + 6) % 7;
            return Enumerable.Repeat<DateOnly?>(null, blanks)
                .Concat(Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month)).Select(offset => (DateOnly?)first.AddDays(offset)));
        }
    }

    protected override void OnParametersSet()
    {
        _slotsByDate = Month.Slots
            .GroupBy(slot => DateOnly.FromDateTime(slot.LocalStart))
            .ToDictionary(group => group.Key, group => group.OrderBy(slot => slot.LocalStart).ToList());
        _selected = WantedDate ?? _slotsByDate.Keys.Order().Cast<DateOnly?>().FirstOrDefault();

        var thisMonth = new DateOnly(Month.Today.Year, Month.Today.Month, 1);
        _previousMonth = Month.Month > thisMonth ? Month.Month.AddMonths(-1) : null;
        _nextMonth = Month.Month.AddMonths(1) <= Month.LastDate ? Month.Month.AddMonths(1) : null;
    }

    private string MonthHref(DateOnly month) => $"{BasePath}?month={month.ToString(ChooseTime.MonthFormat, CultureInfo.InvariantCulture)}";

    private string DateHref(DateOnly date) =>
        $"{BasePath}?month={date.ToString(ChooseTime.MonthFormat, CultureInfo.InvariantCulture)}&date={date.ToString(ChooseTime.DateFormat, CultureInfo.InvariantCulture)}";
}
