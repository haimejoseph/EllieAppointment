using EllieAppointment.Domain.Posts;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>
/// One line of a post. Every run is drawn with its own tag and its text escaped by Blazor, so nothing the owner typed
/// is ever treated as HTML; link addresses are only http or https (see <see cref="PostText"/>).
/// </summary>
public partial class PostInlines
{
    [Parameter, EditorRequired]
    public IReadOnlyList<PostInline> Runs { get; set; } = [];
}
