using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Hours;

/// <summary>A staff member's own weekly hours and time off.</summary>
public partial class StaffHoursDialog
{
    [Inject]
    private StaffScheduleHandler Handler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private StaffScheduleView? _view;
    private bool _hasOwnHours;
    private WeeklyHoursForm _hours = new();
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid StaffId { get; set; }

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();
        if (_view is not null)
        {
            _hasOwnHours = _view.OwnHours is not null;

            // A starting point for someone who gets their own hours: the branch's.
            _hours = WeeklyHoursForm.From(_view.OwnHours ?? _view.BranchHours);
        }
    }

    private async Task LoadAsync() => _view = await Handler.GetAsync(StaffId, CancellationToken.None);

    private async Task SaveHoursAsync()
    {
        _error = null;
        IReadOnlyList<Domain.Availability.WeeklyRange>? ownHours = null;
        if (_hasOwnHours)
        {
            if (!_hours.TryRead(out var ranges, out var problem))
            {
                _error = problem;
                return;
            }

            ownHours = ranges;
        }

        _saving = true;
        var result = await Handler.SetHoursAsync(StaffId, ownHours, CancellationToken.None);
        _saving = false;
        if (result.Succeeded)
        {
            Snackbar.Add($"The hours of {_view!.Name} were saved.", Severity.Success);
            await LoadAsync();
        }
        else
        {
            _error = result.Error;
        }
    }

    private async Task AddTimeOffAsync()
    {
        var parameters = new DialogParameters
        {
            [nameof(TimeBlockDialog.Today)] = _view!.Today,
            [nameof(TimeBlockDialog.AllDay)] = true,
            [nameof(TimeBlockDialog.Intro)] = $"{_view.Name} takes no appointments during this time.",
            [nameof(TimeBlockDialog.Save)] = (Func<TimeBlockInput, Task<Domain.Result>>)(input => Handler.AddTimeOffAsync(StaffId, input, CancellationToken.None)),
            [nameof(TimeBlockDialog.Conflicts)] = (Func<TimeBlockInput, Task<ScheduleConflicts?>>)(input => Handler.TimeOffConflictsAsync(StaffId, input, CancellationToken.None)),
        };
        var dialog = await Dialogs.ShowAsync<TimeBlockDialog>($"Time off for {_view.Name}", parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            await LoadAsync();
        }
    }

    private async Task RemoveTimeOffAsync(TimeBlockView timeOff)
    {
        var result = await Handler.RemoveTimeOffAsync(timeOff.Id, CancellationToken.None);
        _error = result.Error;
        await LoadAsync();
    }
}
