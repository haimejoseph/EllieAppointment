using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>A whole post: title, date, cover, text, and the other pictures as a gallery. Also the owner's preview.</summary>
public partial class PostArticle
{
    [Parameter, EditorRequired]
    public SitePost Post { get; set; } = default!;

    [Parameter, EditorRequired]
    public SiteMedia Media { get; set; } = default!;

    /// <summary>Shown when the business takes appointments online.</summary>
    [Parameter]
    public bool ShowAppointmentButton { get; set; }
}
