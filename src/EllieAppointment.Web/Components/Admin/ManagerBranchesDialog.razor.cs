using EllieAppointment.Application.ClientAdmin;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin;

public partial class ManagerBranchesDialog
{
    [Inject]
    private BranchManagersHandler Managers { get; set; } = default!;

    private IReadOnlyCollection<Guid> _selected = [];
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public ManagerInfo Manager { get; set; } = default!;

    [Parameter, EditorRequired]
    public IReadOnlyList<BranchDetails> AllBranches { get; set; } = [];

    protected override void OnInitialized() => _selected = Manager.Branches.Select(branch => branch.Id).ToList();

    private async Task SaveAsync()
    {
        _saving = true;
        var result = await Managers.ChangeBranchesAsync(Manager.Account.Id, _selected, CancellationToken.None);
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
