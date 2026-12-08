using EllieAppointment.Application.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>A customer's appointments at the admin's branches. Closes with <c>true</c> when one was changed.</summary>
public partial class CustomerDialog
{
    private CustomerHistory? _history;
    private bool _changed;

    [Inject]
    private CustomersHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid CustomerId { get; set; }

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync() => _history = await Handler.HistoryAsync(CustomerId, CancellationToken.None);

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
