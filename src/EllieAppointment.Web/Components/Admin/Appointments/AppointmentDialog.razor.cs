using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>One appointment and what the business can do with it. Closes with <c>true</c> when something changed.</summary>
public partial class AppointmentDialog
{
    private AppointmentView? _appointment;
    private bool _changed;
    private bool _busy;

    [Inject]
    private AppointmentsHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid AppointmentId { get; set; }

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync() => _appointment = await Handler.FindAsync(AppointmentId, CancellationToken.None);

    private static bool CanMark(AppointmentView appointment) =>
        appointment.HasStarted && appointment.Status is AppointmentStatus.Confirmed or AppointmentStatus.Completed or AppointmentStatus.NoShow;

    private void Close() => Dialog.Close(DialogResult.Ok(_changed));

    private async Task MoveAsync()
    {
        var parameters = new DialogParameters { [nameof(MoveAppointmentDialog.Appointment)] = _appointment };
        var dialog = await Dialogs.ShowAsync<MoveAppointmentDialog>("Change time or staff", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The appointment was changed and the customer was emailed.", Severity.Success);
            await ChangedAsync();
        }
    }

    private async Task CancelAppointmentAsync()
    {
        var parameters = new DialogParameters { [nameof(CancelAppointmentDialog.Appointment)] = _appointment };
        var dialog = await Dialogs.ShowAsync<CancelAppointmentDialog>("Cancel appointment", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The appointment was cancelled and the customer was emailed.", Severity.Success);
            await ChangedAsync();
        }
    }

    private Task MarkCompletedAsync() => RunAsync(Handler.MarkCompletedAsync(AppointmentId, CancellationToken.None), "Marked completed.");

    private Task MarkNoShowAsync() => RunAsync(Handler.MarkNoShowAsync(AppointmentId, CancellationToken.None), "Marked a no-show.");

    private async Task RunAsync(Task<Result> action, string success)
    {
        _busy = true;
        var result = await action;
        _busy = false;
        Snackbar.Add(result.Succeeded ? success : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
        if (result.Succeeded)
        {
            await ChangedAsync();
        }
    }

    private async Task ChangedAsync()
    {
        _changed = true;
        await LoadAsync();
    }
}
