using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Hours;

/// <summary>Closes one or more branches for whole days; the owner can pick every branch.</summary>
public partial class ClosureDialog
{
    [Inject]
    private BranchScheduleHandler Handler { get; set; } = default!;

    private DateTime? _firstDate;
    private DateTime? _lastDate;
    private DateTime? _minDate;
    private string? _reason;
    private IReadOnlyCollection<Guid> _branchIds = [];
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    /// <summary>The branches the signed-in admin may close.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<BranchDetails> Branches { get; set; } = [];

    /// <summary>The branch being viewed, chosen to start with.</summary>
    [Parameter, EditorRequired]
    public Guid BranchId { get; set; }

    [Parameter, EditorRequired]
    public DateOnly Today { get; set; }

    protected override void OnInitialized()
    {
        _minDate = _firstDate = _lastDate = Today.ToDateTime(TimeOnly.MinValue);
        _branchIds = [BranchId];
    }

    private void FirstDateChanged()
    {
        if (_lastDate < _firstDate)
        {
            _lastDate = _firstDate;
        }
    }

    private void SelectAll() => _branchIds = [.. Branches.Select(branch => branch.Id)];

    private async Task SaveAsync()
    {
        if (_firstDate is not { } first || _lastDate is not { } last)
        {
            _error = "Choose the first and last day.";
            return;
        }

        _saving = true;
        var result = await Handler.AddClosureAsync(
            new ClosureInput(_branchIds, DateOnly.FromDateTime(first), DateOnly.FromDateTime(last), _reason),
            CancellationToken.None);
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
