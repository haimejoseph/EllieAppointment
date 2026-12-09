using EllieAppointment.Application.Files;
using EllieAppointment.Application.Posts;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Web.Accounts;
using EllieAppointment.Web.Components.Admin;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EllieAppointment.Web.Posts;

/// <summary>
/// The owner's preview of one post, also a draft, as a whole page in the business's own design on the admin address,
/// so the editor can show it in a frame. The site's stylesheet and pictures are served here too, because the client's
/// own <c>/theme</c> addresses answer only on its site. Nothing is cached.
/// </summary>
public static class PostPreviewEndpoints
{
    public const string Root = $"{AdminAreas.AdminHome}/posts";
    public const string NewPost = $"{Root}/new";
    public const string LookPath = $"{Root}/look";

    private const string NoStore = "no-store";

    public static string Editor(Guid postId) => $"{Root}/{postId}";

    public static string Preview(Guid postId) => $"{Root}/{postId}/preview";

    public static IEndpointRouteBuilder MapPostPreview(this IEndpointRouteBuilder endpoints)
    {
        var posts = endpoints.MapGroup(Root).RequireAuthorization(AdminPolicies.Owner);

        posts.MapGet("/{postId:guid}/preview", async Task<IResult> (Guid postId, PostsHandler handler, SiteDirectory directory, HttpContext http) =>
        {
            var post = await handler.PreviewAsync(postId, http.RequestAborted);
            if (!post.Succeeded || await directory.LoadAsync(http.RequestAborted) is not { } site)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = NoStore;
            return new RazorComponentResult<PostPreview>(new Dictionary<string, object?>
            {
                [nameof(PostPreview.Site)] = site,
                [nameof(PostPreview.Post)] = post.Value,
                [nameof(PostPreview.Media)] = SiteMedia.For(site.Look, LookPath, $"v={Uri.EscapeDataString(site.Look.Version)}"),
            });
        });

        posts.MapGet($"/look/{ThemeAssets.StylesheetFile}", async (IThemeStore themes, HttpContext http) =>
        {
            if (await themes.LoadAsync(http.RequestAborted) is not { } theme)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = NoStore;
            return Results.Text(ThemeAssets.Stylesheet(ThemePalette.From(theme.Colors)), "text/css; charset=utf-8");
        });

        posts.MapGet("/look/{name}", async (string name, IThemeStore themes, IFileStorage files, HttpContext http) =>
            ThemeAssets.FromFileName(name) is { } image
                ? await ThemeAssets.PictureAsync(await themes.FindImageKeyAsync(image, http.RequestAborted), files, http, NoStore)
                : Results.NotFound());

        return endpoints;
    }
}
