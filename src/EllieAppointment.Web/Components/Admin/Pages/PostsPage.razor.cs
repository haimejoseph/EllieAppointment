using System.Globalization;
using EllieAppointment.Application.Posts;
using EllieAppointment.Domain.Posts;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class PostsPage
{
    [Inject]
    private PostsHandler Handler { get; set; } = default!;

    private PostsOverview? _overview;
    private string? _error;

    protected override async Task OnInitializedAsync()
    {
        var loaded = await Handler.ListAsync(CancellationToken.None);
        (_overview, _error) = (loaded.Value, loaded.Error);
    }

    private static string StatusText(PostSummary post) => post.Status == PostStatus.Published ? "Published" : "Draft";

    internal static string DateText(DateTime? local) => local?.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) ?? "";
}
