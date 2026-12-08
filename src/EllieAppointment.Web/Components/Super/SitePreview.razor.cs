using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super;

/// <summary>
/// A whole page: the client's home page in the draft design, and a sample appointment step, for the design editor's
/// preview frame. Links and buttons do nothing here (see <c>site-preview-document</c> in <c>site.css</c>).
/// </summary>
public partial class SitePreview
{
    [Parameter, EditorRequired]
    public SiteOverview Site { get; set; } = default!;

    [Parameter, EditorRequired]
    public SiteMedia Media { get; set; } = default!;
}
