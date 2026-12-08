using System.Globalization;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>
/// A month calendar where only dates with free times are links, and the chosen date's free start times. Plain links,
/// no script: <c>?month=2026-12</c> picks the month, <c>&amp;date=2026-12-08</c> the date.
/// </summary>
public partial class ChooseTime
{
    public const string DateFormat = "yyyy-MM-dd";
    public const string MonthFormat = "yyyy-MM";
    public const string TimeFormat = "yyyy-MM-ddTHH:mm";

    private static readonly string[] _weekDays = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

    [Parameter]
    public string BranchSlug { get; set; } = "";

    [Parameter]
    public Guid ServiceId { get; set; }

    /// <summary>A staff member's ID, or "any".</summary>
    [Parameter]
    public string StaffKey { get; set; } = "";

    [SupplyParameterFromQuery(Name = "month")]
    private string? MonthQuery { get; set; }

    [SupplyParameterFromQuery(Name = "date")]
    private string? DateQuery { get; set; }

    [Inject]
    private SlotFinder SlotFinder { get; set; } = default!;

    private SiteOverview? _site;
    private SiteBranch? _branch;
    private SiteService? _service;
    private SiteStaff? _staff;
    private MonthSlots? _month;
    private Dictionary<DateOnly, List<AvailableSlot>> _slotsByDate = [];
    private DateOnly? _selected;
    private DateOnly? _previousMonth;
    private DateOnly? _nextMonth;
    private (int Step, int Steps) _step;

    private string MonthTitle => _month!.Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>The month's dates in Monday-first weeks, with null for the blanks before the first day.</summary>
    private IEnumerable<DateOnly?> CalendarDates
    {
        get
        {
            var first = _month!.Month;
            var blanks = ((int)first.DayOfWeek + 6) % 7;
            return Enumerable.Repeat<DateOnly?>(null, blanks)
                .Concat(Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month)).Select(offset => (DateOnly?)first.AddDays(offset)));
        }
    }

    protected override async Task OnInitializedAsync()
    {
        _site = await Site.LoadAsync(Aborted);
        _branch = _site?.FindBranch(BranchSlug);
        _service = _branch?.FindService(ServiceId);
        if (_site is null || _branch is null || _service is null || !TryFindStaff(_service, StaffKey, out _staff))
        {
            Navigation.NotFound();
            return;
        }

        _step = StepOf(_site, 3);
        DateOnly? wantedDate = DateOnly.TryParseExact(DateQuery, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        DateOnly? wantedMonth = DateOnly.TryParseExact(MonthQuery, MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) ? month : null;

        var found = await SlotFinder.FindMonthAsync(_branch.Id, _service.Id, _staff?.Id, wantedDate ?? wantedMonth, Aborted);
        if (!found.Succeeded)
        {
            Navigation.NotFound();
            return;
        }

        _month = found.Value!;
        _slotsByDate = _month.Slots
            .GroupBy(slot => DateOnly.FromDateTime(slot.LocalStart))
            .ToDictionary(group => group.Key, group => group.OrderBy(slot => slot.LocalStart).ToList());
        _selected = wantedDate ?? _slotsByDate.Keys.Order().Cast<DateOnly?>().FirstOrDefault();

        var thisMonth = new DateOnly(_month.Today.Year, _month.Today.Month, 1);
        _previousMonth = _month.Month > thisMonth ? _month.Month.AddMonths(-1) : null;
        _nextMonth = _month.Month.AddMonths(1) <= _month.LastDate ? _month.Month.AddMonths(1) : null;
    }

    /// <returns>False when the key is neither "any" nor someone who performs the service at the branch.</returns>
    internal static bool TryFindStaff(SiteService service, string staffKey, out SiteStaff? staff)
    {
        staff = null;
        if (staffKey == SiteAreas.AnyStaff)
        {
            return true;
        }

        staff = Guid.TryParse(staffKey, out var staffId) ? service.FindStaff(staffId) : null;
        return staff is not null;
    }

    private string TimesPath => SiteAreas.Times(_branch!.Slug, _service!.Id, _staff?.Id);

    private string MonthHref(DateOnly month) => $"{TimesPath}?month={month.ToString(MonthFormat, CultureInfo.InvariantCulture)}";

    private string DateHref(DateOnly date) =>
        $"{TimesPath}?month={date.ToString(MonthFormat, CultureInfo.InvariantCulture)}&date={date.ToString(DateFormat, CultureInfo.InvariantCulture)}";

    private string DetailsHref(DateTime localStart) =>
        $"{TimesPath}/details?time={Uri.EscapeDataString(localStart.ToString(TimeFormat, CultureInfo.InvariantCulture))}";
}
