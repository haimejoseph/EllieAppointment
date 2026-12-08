using EllieAppointment.Domain.Availability;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>A date, a typed time, and the free start times on that date as shortcuts.</summary>
public partial class FreeStartPicker
{
    [Parameter]
    public DateTime? Date { get; set; }

    [Parameter]
    public EventCallback<DateTime?> DateChanged { get; set; }

    [Parameter]
    public string? Time { get; set; }

    [Parameter]
    public EventCallback<string?> TimeChanged { get; set; }

    [Parameter]
    public DateTime? MinDate { get; set; }

    /// <summary>Free starts on the date, or null when they cannot be looked up yet.</summary>
    [Parameter]
    public IReadOnlyList<AvailableSlot>? Starts { get; set; }

    private async Task DateChangedAsync(DateTime? date)
    {
        Date = date;
        await DateChanged.InvokeAsync(date);
    }

    private async Task TimeChangedAsync(string? time)
    {
        Time = time;
        await TimeChanged.InvokeAsync(time);
    }

    /// <summary>The local start the date and time make, or null when the time is not like 09:00.</summary>
    public static DateTime? LocalStart(DateTime? date, string? time) =>
        date is { } day && TimeOfDayRange.TryParseClock(time, out var minute) ? day.Date.AddMinutes(minute) : null;
}
