using EllieAppointment.Application.Availability;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Hours;

/// <summary>Asks for a stretch of time on the client's clock (blocked time or time off); the caller saves it.</summary>
public partial class TimeBlockDialog
{
    private bool _allDay;
    private DateTime? _startDate;
    private DateTime? _endDate;
    private DateTime? _minDate;
    private string _startTime = "12:00";
    private string _endTime = "13:00";
    private string? _reason;
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    /// <summary>Saves the entry and says whether it worked; a refusal stays in the dialog.</summary>
    [Parameter, EditorRequired]
    public Func<TimeBlockInput, Task<Result>> Save { get; set; } = default!;

    /// <summary>Today in the client's time zone.</summary>
    [Parameter, EditorRequired]
    public DateOnly Today { get; set; }

    [Parameter]
    public bool AllDay { get; set; }

    [Parameter]
    public string? Intro { get; set; }

    protected override void OnInitialized()
    {
        _allDay = AllDay;
        _minDate = _startDate = _endDate = Today.ToDateTime(TimeOnly.MinValue);
    }

    private void StartDateChanged()
    {
        if (_endDate < _startDate)
        {
            _endDate = _startDate;
        }
    }

    private async Task SaveAsync()
    {
        _error = null;
        if (_startDate is not { } startDate || _endDate is not { } endDate)
        {
            _error = "Choose the dates.";
            return;
        }

        DateTime start, end;
        if (_allDay)
        {
            (start, end) = (startDate.Date, endDate.Date.AddDays(1));
        }
        else if (TimeOfDayRange.TryParseClock(_startTime, out var startMinute) && TimeOfDayRange.TryParseClock(_endTime, out var endMinute))
        {
            (start, end) = (startDate.Date.AddMinutes(startMinute), endDate.Date.AddMinutes(endMinute));
        }
        else
        {
            _error = "Write times like 09:00 or 17:30.";
            return;
        }

        _saving = true;
        var result = await Save(new TimeBlockInput(start, end, _reason));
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
