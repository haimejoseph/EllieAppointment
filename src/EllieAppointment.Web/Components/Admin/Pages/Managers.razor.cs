using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class Managers
{
    [Inject]
    private BranchManagersHandler Handler { get; set; } = default!;

    [Inject]
    private IBranchStore Store { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private IReadOnlyList<ManagerInfo> _managers = [];
    private IReadOnlyList<BranchDetails> _branches = [];
    private IReadOnlyCollection<Guid> _selected = [];
    private string? _name, _email, _error;
    private bool _busy;

    protected override async Task OnInitializedAsync() => await LoadAsync();

    private async Task LoadAsync()
    {
        _managers = await Handler.ListAsync(CancellationToken.None);
        _branches = await Store.ListAsync(CancellationToken.None);
    }

    private async Task InviteAsync()
    {
        _busy = true;
        _error = null;
        var result = await Handler.InviteAsync(_name ?? "", _email ?? "", _selected, CancellationToken.None);
        _busy = false;

        if (!result.Succeeded)
        {
            _error = result.Error;
            return;
        }

        Snackbar.Add($"An invite was sent to {_email}.", Severity.Success);
        (_name, _email, _selected) = (null, null, []);
        await LoadAsync();
    }

    private async Task ChangeBranchesAsync(ManagerInfo manager)
    {
        var parameters = new DialogParameters { [nameof(ManagerBranchesDialog.Manager)] = manager, [nameof(ManagerBranchesDialog.AllBranches)] = _branches };
        var dialog = await Dialogs.ShowAsync<ManagerBranchesDialog>("Branches", parameters);
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The branches were saved.", Severity.Success);
            await LoadAsync();
        }
    }

    private Task ResendAsync(ManagerInfo manager) => RunAsync(Handler.ResendInviteAsync(manager.Account.Id, CancellationToken.None), "The invite was sent again.");

    private async Task RemoveAsync(ManagerInfo manager)
    {
        var message = $"{manager.Account.FullName} will be signed out within a minute and their account deleted.";
        if (await Dialogs.ShowMessageBoxAsync("Remove branch manager?", message, yesText: "Remove", cancelText: "Cancel") == true)
        {
            await RunAsync(Handler.RemoveAsync(manager.Account.Id, CancellationToken.None), $"{manager.Account.FullName} was removed.");
        }
    }

    private async Task RunAsync(Task<Result> action, string success)
    {
        var result = await action;
        Snackbar.Add(result.Succeeded ? success : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
        await LoadAsync();
    }
}
