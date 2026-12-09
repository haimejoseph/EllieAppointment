using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Site;
using EllieAppointment.Web.Clients;

namespace EllieAppointment.Web.Posts;

/// <summary>
/// Serves post pictures. On a client's site only pictures of that client's published posts are found; on the admin
/// address the signed-in admin's own client's drafts too, for the editor and its preview. A picture's files never
/// change (a new picture gets a new ID), so they can be cached.
/// </summary>
public static class PostImages
{
    public const string BasePath = "/media/posts";
    public const string WebSize = "web";
    public const string Thumbnail = "thumb";

    /// <param name="basePath">Where the pictures are served: <see cref="BasePath"/>, or a preview's own address.</param>
    /// <param name="imageId">The picture.</param>
    /// <param name="thumbnail">The thumbnail rather than the web size.</param>
    public static string Url(string basePath, Guid imageId, bool thumbnail) => $"{basePath}/{imageId}/{(thumbnail ? Thumbnail : WebSize)}";

    public static IEndpointRouteBuilder MapPostImages(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{BasePath}/{{imageId:guid}}/{{size}}", async (Guid imageId, string size, ClientContext client, SitePosts posts, HttpContext http) =>
        {
            var isAdmin = client.HostKind == HostKind.Admin;
            if ((client.HostKind != HostKind.Client && !isAdmin) || size is not (WebSize or Thumbnail)
                || await posts.OpenImageAsync(imageId, size == Thumbnail, includeDrafts: isAdmin, http.RequestAborted) is not { } picture)
            {
                return Results.NotFound();
            }

            http.Response.Headers.XContentTypeOptions = "nosniff";

            // Unpublishing a post hides its pictures from new visitors at once; copies already cached last a day at most.
            http.Response.Headers.CacheControl = isAdmin ? "private, max-age=86400" : "public, max-age=86400";
            return Results.Stream(picture, "image/jpeg");
        });

        return endpoints;
    }
}
