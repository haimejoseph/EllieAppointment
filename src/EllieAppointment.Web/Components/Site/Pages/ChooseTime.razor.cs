using System.Globalization;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>
/// The free times for the chosen service and staff member, as a <see cref="SlotCalendar"/>: <c>?month=2026-12</c>
/// picks the month, <c>&amp;date=2026-12-08</c> the date.
/// </summary>
public partial class ChooseTime
{
    public const string DateFormat = "yyyy-MM-dd";
    public const string MonthFormat = "yyyy-MM";
    public const string TimeFormat = "yyyy-MM-ddTHH:mm";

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
    private DateOnly? _wantedDate;
    private (int Step, int Steps) _step;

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
        _wantedDate = wantedDate;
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

    private string DetailsHref(DateTime localStart) =>
        $"{TimesPath}/details?time={Uri.EscapeDataString(localStart.ToString(TimeFormat, CultureInfo.InvariantCulture))}";
}
