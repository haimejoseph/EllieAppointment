using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>The header and footer around every page of a client's site. Plain styling until the designs of Phase 8.</summary>
public partial class SiteFrame
{
    [Parameter, EditorRequired]
    public string BusinessName { get; set; } = "";

    [Parameter]
    public bool ShowAppointmentLink { get; set; } = true;

    /// <summary>The home page uses the full width; the appointment steps a narrow column.</summary>
    [Parameter]
    public bool Wide { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    private int Year => TimeProvider.GetUtcNow().Year;
}
