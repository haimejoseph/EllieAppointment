using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Availability;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>Adds a walk-in or phone appointment, confirmed at once. Closes with <c>true</c> when one was added.</summary>
public partial class NewAppointmentDialog
{
    private IReadOnlyList<OfferedService> _services = [];
    private IReadOnlyList<AvailableSlot>? _starts;
    private Guid _branchId;
    private Guid? _serviceId;
    private Guid? _staffId;
    private DateTime? _date;
    private DateTime? _minDate;
    private string? _time;
    private string? _name;
    private string? _email;
    private string? _mobile;
    private string? _notes;
    private bool _saving;
    private string? _error;

    [Inject]
    private AppointmentsHandler Handler { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public IReadOnlyList<BranchDetails> Branches { get; set; } = [];

    [Parameter]
    public Guid? BranchId { get; set; }

    [Parameter]
    public Guid? StaffId { get; set; }

    /// <summary>The date to start on; today when not given or in the past.</summary>
    [Parameter]
    public DateOnly? Date { get; set; }

    private IEnumerable<StaffChoice> StaffOfService => _services.SingleOrDefault(service => service.Id == _serviceId)?.Staff ?? [];

    protected override async Task OnInitializedAsync()
    {
        var today = await Handler.TodayAsync(CancellationToken.None);
        var date = Date is { } given && given > today ? given : today;
        _minDate = today.ToDateTime(TimeOnly.MinValue);
        _date = date.ToDateTime(TimeOnly.MinValue);
        var active = Branches.Where(branch => branch.IsActive).ToList();
        _branchId = active.Any(branch => branch.Id == BranchId) ? BranchId!.Value : active.FirstOrDefault()?.Id ?? Guid.Empty;
        await LoadServicesAsync();
        if (StaffId is { } staffId && _services.FirstOrDefault(service => service.Staff.Any(member => member.Id == staffId)) is { } offered)
        {
            (_serviceId, _staffId) = (offered.Id, staffId);
        }

        await LoadStartsAsync();
    }

    private async Task BranchChangedAsync(Guid branchId)
    {
        _branchId = branchId;
        await LoadServicesAsync();
        await LoadStartsAsync();
    }

    private async Task LoadServicesAsync()
    {
        _services = _branchId == Guid.Empty ? [] : await Handler.ServicesAtAsync(_branchId, CancellationToken.None);
        _serviceId = _services.Count == 1 ? _services[0].Id : null;
        _staffId = null;
    }

    private async Task ServiceChangedAsync(Guid? serviceId)
    {
        _serviceId = serviceId;
        if (!StaffOfService.Any(member => member.Id == _staffId))
        {
            _staffId = null;
        }

        await LoadStartsAsync();
    }

    private async Task StaffChangedAsync(Guid? staffId)
    {
        _staffId = staffId;
        await LoadStartsAsync();
    }

    private async Task DateChangedAsync(DateTime? date)
    {
        _date = date;
        await LoadStartsAsync();
    }

    private async Task LoadStartsAsync() =>
        _starts = _serviceId is { } serviceId && _date is { } date
            ? await Handler.FreeStartsAsync(_branchId, serviceId, _staffId, DateOnly.FromDateTime(date), CancellationToken.None)
            : null;

    private async Task SaveAsync()
    {
        _error = null;
        if (_serviceId is not { } serviceId)
        {
            _error = "Choose a service.";
            return;
        }

        if (FreeStartPicker.LocalStart(_date, _time) is not { } start)
        {
            _error = "Choose a date and write the time like 09:00 or 14:30.";
            return;
        }

        _saving = true;
        var result = await Handler.BookAsync(new NewAppointmentInput(_branchId, serviceId, _staffId, start, _name, _email, _mobile, _notes), CancellationToken.None);
        _saving = false;
        if (result.Succeeded)
        {
            Dialog.Close(DialogResult.Ok(result.Value));
        }
        else
        {
            _error = result.Error;
            await LoadStartsAsync();
        }
    }
}
