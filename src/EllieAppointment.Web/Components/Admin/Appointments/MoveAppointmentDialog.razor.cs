using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>Reschedules or reassigns a confirmed appointment (or both) within its branch.</summary>
public partial class MoveAppointmentDialog
{
    private IReadOnlyList<StaffChoice> _staff = [];
    private IReadOnlyList<AvailableSlot>? _starts;
    private Guid _staffId;
    private DateTime? _date;
    private DateTime? _minDate;
    private string? _time;
    private bool _saving;
    private string? _error;

    [Inject]
    private AppointmentsHandler Handler { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public AppointmentView Appointment { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        _staff = await Handler.StaffForAsync(Appointment.Id, CancellationToken.None);
        _staffId = _staff.Any(member => member.Id == Appointment.StaffId) ? Appointment.StaffId : _staff.FirstOrDefault()?.Id ?? Appointment.StaffId;
        var today = (await Handler.TodayAsync(CancellationToken.None)).ToDateTime(TimeOnly.MinValue);
        _minDate = today;
        _date = Appointment.LocalStart.Date < today ? today : Appointment.LocalStart.Date;
        _time = AppointmentDisplay.Time(Appointment.LocalStart);
        await LoadStartsAsync();
    }

    private async Task StaffChangedAsync(Guid staffId)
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
        _starts = _date is { } date
            ? await Handler.FreeStartsForMoveAsync(Appointment.Id, _staffId, DateOnly.FromDateTime(date), CancellationToken.None)
            : null;

    private async Task SaveAsync()
    {
        _error = null;
        if (FreeStartPicker.LocalStart(_date, _time) is not { } start)
        {
            _error = "Choose a date and write the time like 09:00 or 14:30.";
            return;
        }

        _saving = true;
        var result = await Handler.MoveAsync(Appointment.Id, _staffId, start, CancellationToken.None);
        _saving = false;
        if (result.Succeeded)
        {
            Dialog.Close(DialogResult.Ok(true));
        }
        else
        {
            _error = result.Error;
        }
    }
}
