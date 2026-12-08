using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Web.Components.Admin.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class AppointmentsPage
{
    private const int DefaultDaysBack = 7;
    private const int DefaultDaysAhead = 30;

    private IReadOnlyList<BranchDetails> _branches = [];
    private IReadOnlyList<StaffChoice> _staff = [];
    private AppointmentList _list = new([], false);
    private Guid? _branchId;
    private Guid? _staffId;
    private AppointmentStatus? _status;
    private DateTime? _from;
    private DateTime? _to;
    private DateTime _today;
    private string? _search;
    private bool _upcoming;
    private bool _loading;

    [Inject]
    private AppointmentsHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "branch")]
    public Guid? BranchQuery { get; set; }

    [SupplyParameterFromQuery(Name = "staff")]
    public Guid? StaffQuery { get; set; }

    /// <summary>Shows only upcoming appointments, for example to clear them before deactivating someone.</summary>
    [SupplyParameterFromQuery(Name = "upcoming")]
    public bool UpcomingQuery { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        _branches = await Handler.BranchesAsync(CancellationToken.None);
        _today = (await Handler.TodayAsync(CancellationToken.None)).ToDateTime(TimeOnly.MinValue);
        (_from, _to) = (_today.AddDays(-DefaultDaysBack), _today.AddDays(DefaultDaysAhead));
        _branchId = _branches.Any(branch => branch.Id == BranchQuery) ? BranchQuery : null;
        _upcoming = UpcomingQuery;
        await LoadStaffAsync();
        _staffId = _staff.Any(member => member.Id == StaffQuery) ? StaffQuery : null;
        await LoadAsync();
    }

    private async Task LoadStaffAsync() => _staff = await Handler.StaffOfAsync(_branchId, CancellationToken.None);

    private async Task LoadAsync()
    {
        if (_branches.Count == 0)
        {
            return;
        }

        _loading = true;
        var from = DateOnly.FromDateTime(_from ?? _today);
        var to = DateOnly.FromDateTime(_to ?? _from ?? _today);
        _list = await Handler.ListAsync(new AppointmentListQuery(_branchId, _staffId, _status, from, to, _search, _upcoming), CancellationToken.None);
        _loading = false;
    }

    private async Task BranchChangedAsync(Guid? branchId)
    {
        _branchId = branchId;
        await LoadStaffAsync();
        if (!_staff.Any(member => member.Id == _staffId))
        {
            _staffId = null;
        }

        await LoadAsync();
    }

    private Task StaffChangedAsync(Guid? staffId)
    {
        _staffId = staffId;
        return LoadAsync();
    }

    private Task StatusChangedAsync(AppointmentStatus? status)
    {
        _status = status;
        return LoadAsync();
    }

    private Task UpcomingChangedAsync(bool upcoming)
    {
        _upcoming = upcoming;
        return LoadAsync();
    }

    private Task FromChangedAsync(DateTime? from)
    {
        _from = from;
        if (_to < _from)
        {
            _to = _from;
        }

        return LoadAsync();
    }

    private Task ToChangedAsync(DateTime? to)
    {
        _to = to;
        if (_from > _to)
        {
            _from = _to;
        }

        return LoadAsync();
    }

    private Task SearchChangedAsync(string? search)
    {
        _search = search;
        return LoadAsync();
    }

    private async Task OpenAsync(AppointmentView appointment)
    {
        var parameters = new DialogParameters { [nameof(AppointmentDialog.AppointmentId)] = appointment.Id };
        var dialog = await Dialogs.ShowAsync<AppointmentDialog>("Appointment", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Data: true })
        {
            await LoadAsync();
        }
    }

    private async Task NewAsync()
    {
        var parameters = new DialogParameters
        {
            [nameof(NewAppointmentDialog.Branches)] = _branches,
            [nameof(NewAppointmentDialog.BranchId)] = _branchId,
            [nameof(NewAppointmentDialog.StaffId)] = _staffId,
        };
        var dialog = await Dialogs.ShowAsync<NewAppointmentDialog>("New appointment", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The appointment was added and the customer was emailed.", Severity.Success);
            await LoadAsync();
        }
    }
}
