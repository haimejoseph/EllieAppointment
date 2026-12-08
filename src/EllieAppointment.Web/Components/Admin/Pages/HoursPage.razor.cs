using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Web.Components.Admin.Hours;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class HoursPage
{
    [Inject]
    private BranchScheduleHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private IReadOnlyList<BranchDetails> _branches = [];
    private BranchScheduleView? _view;
    private WeeklyHoursForm _hours = new();
    private int _noticeMinutes;
    private int _cutoffHours;
    private int _daysAhead;
    private int _slotInterval;
    private bool _saving;

    /// <summary>The branch to show first; a branch the admin may not see is ignored.</summary>
    [SupplyParameterFromQuery(Name = "branch")]
    public Guid? BranchId { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        _branches = await Handler.BranchesAsync(CancellationToken.None);
        var branchId = _branches.Any(branch => branch.Id == BranchId) ? BranchId : _branches.FirstOrDefault()?.Id;
        await LoadAsync(branchId);
    }

    private async Task LoadAsync(Guid? branchId)
    {
        _view = branchId is { } id ? await Handler.GetAsync(id, CancellationToken.None) : null;
        if (_view is not null)
        {
            _hours = WeeklyHoursForm.From(_view.OpeningHours);
            (_noticeMinutes, _cutoffHours, _daysAhead, _slotInterval) =
                (_view.Rules.MinimumNoticeMinutes, _view.Rules.CancellationCutoffHours, _view.Rules.MaxDaysAhead, _view.Rules.SlotIntervalMinutes);
        }
    }

    private Task ReloadAsync() => LoadAsync(_view?.Branch.Id);

    private Task BranchChangedAsync(Guid branchId) => LoadAsync(branchId);

    private async Task SaveHoursAsync()
    {
        if (!_hours.TryRead(out var ranges, out var problem))
        {
            Snackbar.Add(problem!, Severity.Error);
            return;
        }

        await RunAsync(Handler.SetOpeningHoursAsync(_view!.Branch.Id, ranges, CancellationToken.None), "The opening hours were saved.");
    }

    private Task SaveRulesAsync() =>
        RunAsync(
            Handler.SetRulesAsync(_view!.Branch.Id, new AppointmentRules(_noticeMinutes, _cutoffHours, _daysAhead, _slotInterval), CancellationToken.None),
            "The appointment rules were saved.");

    private async Task AddClosureAsync()
    {
        var parameters = new DialogParameters
        {
            [nameof(ClosureDialog.Branches)] = _branches,
            [nameof(ClosureDialog.BranchId)] = _view!.Branch.Id,
            [nameof(ClosureDialog.Today)] = _view.Today,
        };
        await ShowAsync<ClosureDialog>("Add closed days", parameters, "The closed days were saved.");
    }

    private Task RemoveClosureAsync(ClosureView closure) =>
        RunAsync(Handler.RemoveClosureAsync(closure.Id, CancellationToken.None), "The closed days were removed.");

    private async Task EditSpecialHoursAsync(SpecialHoursView? existing)
    {
        var parameters = new DialogParameters
        {
            [nameof(SpecialHoursDialog.BranchId)] = _view!.Branch.Id,
            [nameof(SpecialHoursDialog.Today)] = _view.Today,
            [nameof(SpecialHoursDialog.Existing)] = existing,
        };
        await ShowAsync<SpecialHoursDialog>(existing is null ? "Add special hours" : $"Special hours on {ScheduleDisplay.Date(existing.Date)}", parameters, "The special hours were saved.");
    }

    private Task RemoveSpecialHoursAsync(SpecialHoursView special) =>
        RunAsync(Handler.SetSpecialHoursAsync(_view!.Branch.Id, special.Date, [], CancellationToken.None), "The special hours were removed.");

    private async Task BlockTimeAsync()
    {
        var branchId = _view!.Branch.Id;
        var parameters = new DialogParameters
        {
            [nameof(TimeBlockDialog.Today)] = _view.Today,
            [nameof(TimeBlockDialog.Intro)] = $"Nobody at {_view.Branch.Name} takes appointments during this time.",
            [nameof(TimeBlockDialog.Save)] = (Func<TimeBlockInput, Task<Result>>)(input => Handler.BlockTimeAsync(branchId, input, CancellationToken.None)),
            [nameof(TimeBlockDialog.Conflicts)] = (Func<TimeBlockInput, Task<ScheduleConflicts?>>)(input => Handler.BlockedTimeConflictsAsync(branchId, input, CancellationToken.None)),
        };
        await ShowAsync<TimeBlockDialog>("Block time", parameters, "The time was blocked.");
    }

    private Task RemoveBlockedTimeAsync(TimeBlockView blocked) =>
        RunAsync(Handler.RemoveBlockedTimeAsync(blocked.Id, CancellationToken.None), "The blocked time was removed.");

    private async Task ShowAsync<TDialog>(string title, DialogParameters parameters, string success)
        where TDialog : ComponentBase
    {
        var dialog = await Dialogs.ShowAsync<TDialog>(title, parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add(success, Severity.Success);
            await ReloadAsync();
        }
    }

    private async Task RunAsync(Task<Result> action, string success)
    {
        _saving = true;
        var result = await action;
        _saving = false;
        Snackbar.Add(result.Succeeded ? success : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
        if (result.Succeeded)
        {
            await ReloadAsync();
        }
    }
}
