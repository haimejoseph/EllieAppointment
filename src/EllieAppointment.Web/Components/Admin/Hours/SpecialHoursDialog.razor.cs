using EllieAppointment.Application.Availability;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Hours;

/// <summary>Sets a branch's hours on one date, instead of its weekly hours.</summary>
public partial class SpecialHoursDialog
{
    [Inject]
    private BranchScheduleHandler Handler { get; set; } = default!;

    private DateTime? _date;
    private DateTime? _minDate;
    private List<TimeRangeRow> _rows = [];
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid BranchId { get; set; }

    [Parameter, EditorRequired]
    public DateOnly Today { get; set; }

    /// <summary>The date to change, or null to add one.</summary>
    [Parameter]
    public SpecialHoursView? Existing { get; set; }

    protected override void OnInitialized()
    {
        _minDate = Today.ToDateTime(TimeOnly.MinValue);
        _date = (Existing?.Date ?? Today).ToDateTime(TimeOnly.MinValue);
        _rows = Existing is { } existing ? [.. existing.Hours.Select(TimeRangeRow.From)] : [new TimeRangeRow()];
    }

    private void AddRow() => _rows.Add(_rows.Count == 0 ? new TimeRangeRow() : new TimeRangeRow { Start = _rows[^1].End, End = _rows[^1].End });

    private async Task SaveAsync()
    {
        _error = null;
        if (_date is not { } date)
        {
            _error = "Choose the date.";
            return;
        }

        if (_rows.Count == 0)
        {
            _error = "Add at least one time range. To close the whole day, add a closed day instead.";
            return;
        }

        if (!TimeRangeRow.TryRead(_rows, "", out var hours, out var problem))
        {
            _error = char.ToUpperInvariant(problem![0]) + problem[1..];
            return;
        }

        _saving = true;
        var result = await Handler.SetSpecialHoursAsync(BranchId, DateOnly.FromDateTime(date), hours, CancellationToken.None);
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
