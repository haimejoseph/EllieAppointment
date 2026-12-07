using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Admin.Hours;

/// <summary>Shows the start times customers would see, to check a branch's hours and rules.</summary>
public partial class SlotPreview
{
    [Inject]
    private BranchScheduleHandler Handler { get; set; } = default!;

    private IReadOnlyList<OfferedService> _choices = [];
    private Guid _serviceId;
    private Guid? _staffId;
    private DateTime? _date;
    private DateTime? _minDate;
    private IReadOnlyList<AvailableSlot>? _slots;
    private string? _error;
    private Guid _loadedBranchId;

    [Parameter, EditorRequired]
    public Guid BranchId { get; set; }

    [Parameter, EditorRequired]
    public DateOnly Today { get; set; }

    private OfferedService? SelectedService => _choices.FirstOrDefault(service => service.Id == _serviceId);

    protected override async Task OnParametersSetAsync()
    {
        _minDate = Today.ToDateTime(TimeOnly.MinValue);
        _date ??= _minDate.Value.AddDays(1);
        if (_loadedBranchId != BranchId)
        {
            _loadedBranchId = BranchId;
            _choices = await Handler.PreviewChoicesAsync(BranchId, CancellationToken.None);
            _serviceId = _choices.FirstOrDefault()?.Id ?? Guid.Empty;
            _staffId = null;
            _slots = null;
            _error = null;
        }
    }

    private void ServiceChanged()
    {
        _staffId = null;
        _slots = null;
    }

    private async Task ShowAsync()
    {
        if (_date is not { } date)
        {
            return;
        }

        var day = DateOnly.FromDateTime(date);
        var result = await Handler.PreviewSlotsAsync(new SlotQuery(BranchId, _serviceId, _staffId, day, day), CancellationToken.None);
        (_slots, _error) = (result.Value, result.Error);
    }

    private string StaffNames(AvailableSlot slot)
    {
        var names = SelectedService?.Staff.Where(member => slot.StaffIds.Contains(member.Id)).Select(member => member.Name) ?? [];
        return $"Free: {string.Join(", ", names)}";
    }
}
