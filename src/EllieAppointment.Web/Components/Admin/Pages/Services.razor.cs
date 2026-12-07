using System.Globalization;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class Services
{
    [Inject]
    private ServicesHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private ServiceList _list = new("", [], []);

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync() => _list = await Handler.ListAsync(CancellationToken.None);

    private static string DurationText(ServiceOverview service)
    {
        var buffers = service.BufferBeforeMinutes + service.BufferAfterMinutes;
        return buffers == 0 ? $"{service.DurationMinutes} min" : $"{service.DurationMinutes} min (+{buffers} buffer)";
    }

    private string PriceText(decimal? price) =>
        price is { } value ? $"{value.ToString("N2", CultureInfo.InvariantCulture)} {_list.Currency}" : "Not shown";

    private static string StaffText(int count) => count switch
    {
        0 => "no staff",
        1 => "1 staff",
        _ => $"{count} staff",
    };

    private static string BranchHint(ServiceAtBranch branch) =>
        branch.IsBookable ? "Customers can choose it here." : "Not bookable here yet: no active staff member of this branch performs it.";

    private async Task EditAsync(ServiceOverview? service)
    {
        var parameters = new DialogParameters { [nameof(ServiceDialog.Existing)] = service, [nameof(ServiceDialog.Branches)] = _list.Branches };
        var dialog = await Dialogs.ShowAsync<ServiceDialog>(service is null ? "Add service" : $"Edit {service.Name}", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The service was saved.", Severity.Success);
            await LoadAsync();
        }
    }

    private async Task DeactivateAsync(ServiceOverview service)
    {
        var message = $"{service.Name} will no longer be offered at any branch. It is kept, and you can reactivate it later.";
        if (await Dialogs.ShowMessageBoxAsync("Deactivate service?", message, yesText: "Deactivate", cancelText: "Cancel") == true)
        {
            await RunAsync(Handler.DeactivateAsync(service.Id, CancellationToken.None), $"{service.Name} was deactivated.");
        }
    }

    private Task ReactivateAsync(ServiceOverview service) =>
        RunAsync(Handler.ReactivateAsync(service.Id, CancellationToken.None), $"{service.Name} is active again.");

    private async Task RunAsync(Task<Result> action, string success)
    {
        var result = await action;
        Snackbar.Add(result.Succeeded ? success : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
        await LoadAsync();
    }
}
