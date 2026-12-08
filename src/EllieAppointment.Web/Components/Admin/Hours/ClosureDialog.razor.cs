using EllieAppointment.Application.Appointments;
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
    private ScheduleConflicts? _conflicts;
    private ClosureInput? _lastInput;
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
        _lastInput = new ClosureInput(_branchIds, DateOnly.FromDateTime(first), DateOnly.FromDateTime(last), _reason);
        var result = await Handler.AddClosureAsync(_lastInput, CancellationToken.None);
        if (result.Succeeded)
        {
            Dialog.Close(DialogResult.Ok(true));
            return;
        }

        _conflicts = await FindConflictsAsync();
        _error = _conflicts is null ? result.Error : null;
        _saving = false;
    }

    /// <summary>After an appointment in the way was moved or cancelled: lists those left, if any.</summary>
    private async Task RecheckAsync() => _conflicts = await FindConflictsAsync();

    private async Task<ScheduleConflicts?> FindConflictsAsync() =>
        _lastInput is not null && await Handler.ClosureConflictsAsync(_lastInput, CancellationToken.None) is { Appointments.Count: > 0 } found ? found : null;
}
