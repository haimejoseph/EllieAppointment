using EllieAppointment.Domain.Posts;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>A post's text as read by <see cref="PostText"/>: subheadings, paragraphs, and bullet lists.</summary>
public partial class PostBody
{
    [Parameter, EditorRequired]
    public IReadOnlyList<PostBlock> Blocks { get; set; } = [];
}
