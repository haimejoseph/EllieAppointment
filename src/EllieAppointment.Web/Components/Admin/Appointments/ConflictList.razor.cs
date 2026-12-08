using EllieAppointment.Application.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>The appointments in the way of blocked time, closed days, or time off, with ways to clear them.</summary>
public partial class ConflictList
{
    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Parameter, EditorRequired]
    public ScheduleConflicts Conflicts { get; set; } = default!;

    /// <summary>Called after an appointment was moved or cancelled.</summary>
    [Parameter]
    public EventCallback Changed { get; set; }

    private async Task MoveAsync(AppointmentView appointment)
    {
        var parameters = new DialogParameters { [nameof(MoveAppointmentDialog.Appointment)] = appointment };
        var dialog = await Dialogs.ShowAsync<MoveAppointmentDialog>("Change time or staff", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The appointment was changed and the customer was emailed.", Severity.Success);
            await Changed.InvokeAsync();
        }
    }

    private async Task CancelAsync(AppointmentView appointment)
    {
        var parameters = new DialogParameters
        {
            [nameof(CancelAppointmentDialog.Appointment)] = appointment,
            [nameof(CancelAppointmentDialog.Avoid)] = Conflicts.Range,
        };
        var dialog = await Dialogs.ShowAsync<CancelAppointmentDialog>("Cancel appointment", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The appointment was cancelled and the customer was emailed.", Severity.Success);
            await Changed.InvokeAsync();
        }
    }
}
