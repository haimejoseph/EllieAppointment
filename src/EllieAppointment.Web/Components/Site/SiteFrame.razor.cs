using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>
/// The header and footer around every page of a client's site. <c>data-layout</c> picks the design in
/// <c>site.css</c>; the client's colors come from its theme stylesheet.
/// </summary>
public partial class SiteFrame
{
    [Parameter, EditorRequired]
    public SiteOverview Site { get; set; } = default!;

    /// <summary>The live site's addresses unless set; the super-admin's preview sets its own.</summary>
    [Parameter]
    public SiteMedia? Pictures { get; set; }

    [Parameter]
    public bool ShowAppointmentLink { get; set; } = true;

    /// <summary>The home page has full-width sections and links to them; other pages a narrow column.</summary>
    [Parameter]
    public bool IsHome { get; set; }

    /// <summary>A wider column, for pages of cards such as the posts.</summary>
    [Parameter]
    public bool IsWide { get; set; }

    /// <summary>
    /// The page's own head tags. Blazor shows only the last <c>HeadContent</c> rendered, so pages pass theirs here
    /// instead of writing their own, which would hide the stylesheet or be hidden by it.
    /// </summary>
    [Parameter]
    public RenderFragment? Head { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    private SiteMedia Media => Pictures ?? ThemeAssets.Live(Site.Look);

    private string Layout => Site.Look.Design.ToString().ToLowerInvariant();

    private int Year => TimeProvider.GetUtcNow().Year;
}
