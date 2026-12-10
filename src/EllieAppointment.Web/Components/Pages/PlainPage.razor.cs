using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Pages;

/// <summary>
/// A plain card for error and "not found" pages off a client's site. It needs no data, so it still renders when the
/// database is what failed.
/// </summary>
public partial class PlainPage
{
    [Parameter]
    public RenderFragment? ChildContent { get; set; }
}
