using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

public partial class StepHeader
{
    [Parameter, EditorRequired]
    public string Title { get; set; } = "";

    [Parameter]
    public int Step { get; set; }

    [Parameter]
    public int Steps { get; set; }

    [Parameter]
    public string? BackHref { get; set; }

    [Parameter]
    public string BackText { get; set; } = "Back";
}
