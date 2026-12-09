using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>Posts as cards linking to each post: on the posts page and in the home page's latest posts.</summary>
public partial class PostCards
{
    [Parameter, EditorRequired]
    public IReadOnlyList<SitePostSummary> Posts { get; set; } = [];

    [Parameter, EditorRequired]
    public SiteMedia Media { get; set; } = default!;

    /// <summary>2 on the posts page, 3 inside the home page's section.</summary>
    [Parameter]
    public int HeadingLevel { get; set; } = 2;
}
