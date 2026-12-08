using System.Globalization;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>
/// The customer moves their appointment to another free time with the same staff member: a <see cref="SlotCalendar"/>
/// of free times, then <c>?time=</c> asks to confirm, and the post moves it. The server checks the time again.
/// </summary>
public partial class ChangeAppointment
{
    [Parameter]
    public string Token { get; set; } = "";

    [SupplyParameterFromQuery(Name = "month")]
    private string? MonthQuery { get; set; }

    [SupplyParameterFromQuery(Name = "date")]
    private string? DateQuery { get; set; }

    [SupplyParameterFromQuery(Name = "time")]
    private string? TimeQuery { get; set; }

    [Inject]
    private ManageAppointmentHandler Handler { get; set; } = default!;

    private SiteOverview? _site;
    private ManagedAppointment? _managed;
    private MonthSlots? _month;
    private DateOnly? _wantedDate;
    private DateTime? _newStart;
    private string? _error;

    protected override async Task OnInitializedAsync()
    {
        KeepPrivate();
        _site = await Site.LoadAsync(Aborted);
        _managed = _site is null ? null : await Handler.FindAsync(Token, Aborted);
        if (_managed is null)
        {
            Navigation.NotFound();
            return;
        }

        if (!_managed.CanChange)
        {
            _error = ManageAppointmentHandler.NotOnline;
            return;
        }

        if (DateTime.TryParseExact(TimeQuery, ChooseTime.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            _newStart = time;
            return;
        }

        _wantedDate = DateOnly.TryParseExact(DateQuery, ChooseTime.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        DateOnly? wantedMonth = DateOnly.TryParseExact(MonthQuery, ChooseTime.MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) ? month : null;
        var found = await Handler.FreeTimesAsync(Token, _wantedDate ?? wantedMonth, Aborted);
        if (found.Succeeded)
        {
            _month = found.Value;
        }
        else
        {
            _error = found.Error;
        }
    }

    private async Task MoveAsync()
    {
        var moved = _newStart is { } start ? await Handler.MoveAsync(Token, start, Aborted) : Domain.Result.Failure(ManageAppointmentHandler.TimeNotFree);
        if (moved.Succeeded)
        {
            Navigation.NavigateTo($"{SiteAreas.Manage(Token)}?done=moved");
            return;
        }

        _error = moved.Error;
    }

    private string TimeHref(DateTime localStart) =>
        $"{SiteAreas.ManageChange(Token)}?time={Uri.EscapeDataString(localStart.ToString(ChooseTime.TimeFormat, CultureInfo.InvariantCulture))}";
}
