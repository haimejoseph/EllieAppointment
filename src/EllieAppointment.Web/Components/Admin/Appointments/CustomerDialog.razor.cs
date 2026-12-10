using EllieAppointment.Application.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>A customer's appointments at the admin's branches. Closes with <c>true</c> when one was changed.</summary>
public partial class CustomerDialog
{
    private CustomerHistory? _history;
    private bool _changed;
    private bool _erasing;

    [Inject]
    private CustomersHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private CustomerDataHandler DataHandler { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid CustomerId { get; set; }

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync() => _history = await Handler.HistoryAsync(CustomerId, CancellationToken.None);

    /// <summary>The customer's erasure request: confirmed first, because it cannot be undone.</summary>
    private async Task EraseAsync()
    {
        var confirmed = await Dialogs.ShowMessageBoxAsync(
            "Erase this customer's details?",
            "Their name, email, mobile number, and notes are removed from every appointment, which stay as \"Erased customer\" "
            + "so your calendar and counts stay right. Their messages and the customer record are deleted. "
            + "This cannot be undone. Download their data first if they asked for a copy.",
            yesText: "Erase",
            cancelText: "Cancel");
        if (confirmed != true)
        {
            return;
        }

        _erasing = true;
        var erased = await DataHandler.EraseAsync(CustomerId, CancellationToken.None);
        _erasing = false;
        if (!erased.Succeeded)
        {
            Snackbar.Add(erased.Error!, Severity.Warning);
            return;
        }

        Snackbar.Add("The customer's details were erased.", Severity.Success);
        Dialog.Close(DialogResult.Ok(true));
    }

    private async Task OpenAsync(AppointmentView appointment)
    {
        var parameters = new DialogParameters { [nameof(AppointmentDialog.AppointmentId)] = appointment.Id };
        var dialog = await Dialogs.ShowAsync<AppointmentDialog>("Appointment", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Data: true })
        {
            _changed = true;
            await LoadAsync();
        }
    }
}
