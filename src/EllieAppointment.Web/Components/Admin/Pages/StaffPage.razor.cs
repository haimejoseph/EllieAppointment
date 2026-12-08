using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain;
using EllieAppointment.Web.Components.Admin.Hours;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class StaffPage
{
    [Inject]
    private StaffHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private StaffList _list = new([], [], [], null, 0);
    private Guid? _branchFilter;

    private IEnumerable<StaffDetails> VisibleStaff =>
        _branchFilter is { } branchId ? _list.Staff.Where(member => member.BranchId == branchId) : _list.Staff;

    private string LimitText => _list.StaffLimit is { } limit
        ? $"Your plan allows {limit} active staff; {_list.ActiveStaff} are active."
        : "";

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync() => _list = await Handler.ListAsync(CancellationToken.None);

    private string ServiceNames(StaffDetails member) =>
        string.Join(", ", _list.Services.Where(service => member.ServiceIds.Contains(service.Id)).Select(service => service.Name));

    private async Task EditAsync(StaffDetails? member)
    {
        var parameters = new DialogParameters
        {
            [nameof(StaffDialog.Existing)] = member,
            [nameof(StaffDialog.Branches)] = _list.Branches,
            [nameof(StaffDialog.Services)] = _list.Services,
            [nameof(StaffDialog.DefaultBranchId)] = _branchFilter,
        };
        var dialog = await Dialogs.ShowAsync<StaffDialog>(member is null ? "Add staff" : $"Edit {member.Name}", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false, Data: string message })
        {
            Snackbar.Add(message, Severity.Success);
        }

        await LoadAsync();
    }

    private async Task HoursAsync(StaffDetails member)
    {
        var parameters = new DialogParameters { [nameof(StaffHoursDialog.StaffId)] = member.Id };
        var dialog = await Dialogs.ShowAsync<StaffHoursDialog>($"Hours of {member.Name}", parameters, new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });
        await dialog.Result;
    }

    private async Task DeactivateAsync(StaffDetails member)
    {
        var message = $"{member.Name} will no longer be offered to customers. Their details are kept, and you can reactivate them later.";
        if (await Dialogs.ShowMessageBoxAsync("Deactivate staff member?", message, yesText: "Deactivate", cancelText: "Cancel") == true)
        {
            var result = await Handler.DeactivateAsync(member.Id, CancellationToken.None);
            if (result.Succeeded)
            {
                Snackbar.Add($"{member.Name} was deactivated.", Severity.Success);
            }
            else
            {
                // The usual refusal is upcoming appointments: offer the list that clears them.
                Snackbar.Add(result.Error!, Severity.Error, options =>
                {
                    options.Action = "See upcoming appointments";
                    options.RequireInteraction = true;
                    options.OnClick = _ =>
                    {
                        Navigation.NavigateTo($"/admin/appointments?staff={member.Id}&upcoming=true");
                        return Task.CompletedTask;
                    };
                });
            }

            await LoadAsync();
        }
    }

    private Task ReactivateAsync(StaffDetails member) =>
        RunAsync(Handler.ReactivateAsync(member.Id, CancellationToken.None), $"{member.Name} is active again.");

    private async Task RunAsync(Task<Result> action, string success)
    {
        var result = await action;
        Snackbar.Add(result.Succeeded ? success : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
        await LoadAsync();
    }
}
