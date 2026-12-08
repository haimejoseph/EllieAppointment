using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Availability;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>Cancels a confirmed appointment for the business, optionally suggesting new times to the customer.</summary>
public partial class CancelAppointmentDialog
{
    private bool _suggestTimes = true;
    private bool _saving;
    private string? _error;

    [Inject]
    private AppointmentsHandler Handler { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public AppointmentView Appointment { get; set; } = default!;

    /// <summary>Time about to be blocked, which suggested times must miss.</summary>
    [Parameter]
    public InstantRange? Avoid { get; set; }

    private async Task CancelAppointmentAsync()
    {
        _saving = true;
        var result = await Handler.CancelAsync(Appointment.Id, _suggestTimes, CancellationToken.None, Avoid);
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
