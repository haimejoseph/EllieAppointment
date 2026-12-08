using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class Branches
{
    [Inject]
    private IBranchStore Store { get; set; } = default!;

    [Inject]
    private BranchesHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private IReadOnlyList<BranchDetails> _branches = [];

    protected override async Task OnInitializedAsync() => await LoadAsync();

    private async Task LoadAsync() => _branches = await Store.ListAsync(CancellationToken.None);

    private async Task EditAsync(BranchDetails? branch)
    {
        var parameters = new DialogParameters { [nameof(BranchDialog.Existing)] = branch };
        var dialog = await Dialogs.ShowAsync<BranchDialog>(branch is null ? "Add branch" : $"Edit {branch.Name}", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The branch was saved.", Severity.Success);
            await LoadAsync();
        }
    }

    private async Task DeactivateAsync(BranchDetails branch)
    {
        var message = $"{branch.Name} will no longer be offered to customers. Its data is kept, and you can reactivate it later.";
        if (await Dialogs.ShowMessageBoxAsync("Deactivate branch?", message, yesText: "Deactivate", cancelText: "Cancel") == true)
        {
            var result = await Handler.DeactivateAsync(branch.Id, CancellationToken.None);
            if (result.Succeeded)
            {
                Snackbar.Add($"{branch.Name} was deactivated.", Severity.Success);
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
                        Navigation.NavigateTo($"/admin/appointments?branch={branch.Id}&upcoming=true");
                        return Task.CompletedTask;
                    };
                });
            }

            await LoadAsync();
        }
    }

    private Task ReactivateAsync(BranchDetails branch) =>
        RunAsync(Handler.ReactivateAsync(branch.Id, CancellationToken.None), $"{branch.Name} is active again.");

    private async Task RunAsync(Task<Result> action, string success)
    {
        var result = await action;
        Snackbar.Add(result.Succeeded ? success : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
        await LoadAsync();
    }
}
