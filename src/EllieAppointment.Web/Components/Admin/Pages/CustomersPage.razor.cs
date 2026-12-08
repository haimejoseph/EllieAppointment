using EllieAppointment.Application.Appointments;
using EllieAppointment.Web.Components.Admin.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class CustomersPage
{
    private CustomerList _list = new([], false);
    private string? _search;

    [Inject]
    private CustomersHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync() => _list = await Handler.ListAsync(_search, CancellationToken.None);

    private Task SearchChangedAsync(string? search)
    {
        _search = search;
        return LoadAsync();
    }

    private async Task OpenAsync(CustomerSummary customer)
    {
        var parameters = new DialogParameters { [nameof(CustomerDialog.CustomerId)] = customer.Id };
        var dialog = await Dialogs.ShowAsync<CustomerDialog>(customer.Name, parameters, new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });
        if (await dialog.Result is { Data: true })
        {
            await LoadAsync();
        }
    }
}
