using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Admin.Hours;

public partial class WeeklyHoursEditor
{
    [Parameter, EditorRequired]
    public WeeklyHoursForm Form { get; set; } = new();

    /// <summary>Shown for a day without hours.</summary>
    [Parameter]
    public string EmptyText { get; set; } = "Closed";

    private void Remove(DayOfWeek day, TimeRangeRow row) => Form.Days[day].Remove(row);
}
