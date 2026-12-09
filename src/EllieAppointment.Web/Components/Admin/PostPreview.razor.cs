using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Admin;

/// <summary>
/// A whole page: one post in the business's design, for the post editor's preview frame. Links do nothing here (see
/// <c>site-preview-document</c> in <c>site.css</c>).
/// </summary>
public partial class PostPreview
{
    [Parameter, EditorRequired]
    public SiteOverview Site { get; set; } = default!;

    [Parameter, EditorRequired]
    public SitePost Post { get; set; } = default!;

    [Parameter, EditorRequired]
    public SiteMedia Media { get; set; } = default!;
}
