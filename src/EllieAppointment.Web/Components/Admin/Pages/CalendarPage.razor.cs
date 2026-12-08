using System.Globalization;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Web.Components.Admin.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

/// <summary>A branch's appointments on a day (a column per staff member) or a week (a column per day).</summary>
public partial class CalendarPage
{
    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    private IReadOnlyList<BranchDetails> _branches = [];
    private IReadOnlyList<StaffChoice> _staffChoices = [];
    private CalendarView? _view;
    private CalendarGrid? _grid;
    private DateOnly _date;
    private bool _week;
    private Guid? _staffId;

    [Inject]
    private AppointmentsHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "branch")]
    public Guid? BranchQuery { get; set; }

    /// <summary>The date to show, like 2026-12-08; today when missing.</summary>
    [SupplyParameterFromQuery(Name = "date")]
    public string? DateQuery { get; set; }

    /// <summary>"week" shows the week of the date.</summary>
    [SupplyParameterFromQuery(Name = "view")]
    public string? ViewQuery { get; set; }

    private string Heading => _week
        ? $"{CalendarLayout.WeekOf(_date).ToString("d MMM", _culture)} to {CalendarLayout.WeekOf(_date).AddDays(6).ToString("d MMM yyyy", _culture)}"
        : _date.ToString("dddd d MMMM yyyy", _culture);

    protected override async Task OnParametersSetAsync()
    {
        _branches = await Handler.BranchesAsync(CancellationToken.None);
        _date = DateOnly.TryParseExact(DateQuery, "yyyy-MM-dd", _culture, DateTimeStyles.None, out var date) ? date : await Handler.TodayAsync(CancellationToken.None);
        _week = string.Equals(ViewQuery, "week", StringComparison.OrdinalIgnoreCase);
        var branchId = _branches.Any(branch => branch.Id == BranchQuery) ? BranchQuery : _branches.FirstOrDefault()?.Id;
        await LoadAsync(branchId);
    }

    private async Task LoadAsync(Guid? branchId)
    {
        if (branchId is not { } id)
        {
            (_view, _grid) = (null, null);
            return;
        }

        var (from, to) = _week ? (CalendarLayout.WeekOf(_date), CalendarLayout.WeekOf(_date).AddDays(6)) : (_date, _date);
        _view = await Handler.CalendarAsync(id, from, to, _week ? _staffId : null, CancellationToken.None);
        _grid = _view is null ? null : _week ? CalendarLayout.Week(_view, from) : CalendarLayout.Day(_view, _date);
        if (_view is not null && (_staffId is null || _staffChoices.Count == 0))
        {
            _staffChoices = _view.Staff;
        }
    }

    private Task ReloadAsync() => LoadAsync(_view?.Branch.Id);

    private async Task BranchChangedAsync(Guid branchId)
    {
        (_staffId, _staffChoices) = (null, []);
        await LoadAsync(branchId);
    }

    private Task WeekChangedAsync(bool week)
    {
        _week = week;
        return ReloadAsync();
    }

    private Task StaffChangedAsync(Guid? staffId)
    {
        _staffId = staffId;
        return ReloadAsync();
    }

    private Task StepAsync(int direction)
    {
        _date = _date.AddDays(direction * (_week ? 7 : 1));
        return ReloadAsync();
    }

    private async Task TodayAsync()
    {
        _date = await Handler.TodayAsync(CancellationToken.None);
        await ReloadAsync();
    }

    private static string Px(double pixels) => $"{pixels.ToString("0.#", _culture)}px";

    private static string Pct(double percent) => $"{percent.ToString("0.##", _culture)}%";

    private static string StatusClass(AppointmentView appointment) => appointment.Status switch
    {
        AppointmentStatus.Unverified => "waiting",
        AppointmentStatus.Completed => "completed",
        AppointmentStatus.NoShow => "noshow",
        _ => "confirmed",
    };

    private static string Tooltip(AppointmentView appointment) =>
        $"{AppointmentDisplay.Times(appointment)}, {appointment.ServiceName} with {appointment.StaffName}, {appointment.CustomerName} ({appointment.StatusText})";

    private async Task OpenAsync(AppointmentView appointment)
    {
        var parameters = new DialogParameters { [nameof(AppointmentDialog.AppointmentId)] = appointment.Id };
        var dialog = await Dialogs.ShowAsync<AppointmentDialog>("Appointment", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Data: true })
        {
            await ReloadAsync();
        }
    }

    private async Task NewAsync()
    {
        var parameters = new DialogParameters
        {
            [nameof(NewAppointmentDialog.Branches)] = _branches,
            [nameof(NewAppointmentDialog.BranchId)] = _view?.Branch.Id,
            [nameof(NewAppointmentDialog.StaffId)] = _staffId,
            [nameof(NewAppointmentDialog.Date)] = _date,
        };
        var dialog = await Dialogs.ShowAsync<NewAppointmentDialog>("New appointment", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The appointment was added and the customer was emailed.", Severity.Success);
            await ReloadAsync();
        }
    }
}
