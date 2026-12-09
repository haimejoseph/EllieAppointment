using System.Globalization;
using System.Security.Claims;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Web.Accounts;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Components.Super;
using EllieAppointment.Web.Posts;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EllieAppointment.Web.Branding;

/// <summary>
/// The super-admin's preview of a client's site with an unsaved design, on the admin address (so the editor can show
/// it in a frame). It renders the real home page with the client's real services, branches, and published posts, read
/// through the client's own data access, and the draft's colors, text, and pictures. Nothing is cached.
/// </summary>
public static class BrandingPreviewEndpoints
{
    private const string NoStore = "no-store";

    public static string PagePath(Guid clientId, string token) => $"{AdminAreas.SuperHome}/clients/{clientId}/preview/{token}";

    public static IEndpointRouteBuilder MapBrandingPreview(this IEndpointRouteBuilder endpoints)
    {
        var preview = endpoints.MapGroup($"{AdminAreas.SuperHome}/clients/{{clientId:guid}}/preview/{{token}}").RequireAuthorization(AdminPolicies.SuperAdmin);

        preview.MapGet("", async Task<IResult> (Guid clientId, string token, BrandingPreviews previews, IServiceScopeFactory scopes, HttpContext http) =>
        {
            if (previews.Find(clientId, token) is not { } draft || await LoadSiteAsync(scopes, clientId, http.RequestAborted) is not { } site)
            {
                return Results.NotFound();
            }

            var look = draft.ToLook();
            var media = SiteMedia.For(look, PagePath(clientId, token), $"r={draft.Revision.ToString(CultureInfo.InvariantCulture)}", $"{PagePath(clientId, token)}/posts");
            http.Response.Headers.CacheControl = NoStore;
            return new RazorComponentResult<SitePreview>(new Dictionary<string, object?>
            {
                [nameof(SitePreview.Site)] = site with { Look = look },
                [nameof(SitePreview.Media)] = media,
            });
        });

        preview.MapGet($"/{ThemeAssets.StylesheetFile}", (Guid clientId, string token, BrandingPreviews previews, HttpContext http) =>
        {
            if (previews.Find(clientId, token) is not { } draft)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = NoStore;
            return Results.Text(ThemeAssets.Stylesheet(ThemePalette.From(draft.Colors)), "text/css; charset=utf-8");
        });

        preview.MapGet("/posts/{imageId:guid}/{size}", async (Guid clientId, string token, Guid imageId, string size, BrandingPreviews previews, IServiceScopeFactory scopes, HttpContext http) =>
        {
            if (previews.Find(clientId, token) is null || size is not (PostImages.WebSize or PostImages.Thumbnail))
            {
                return Results.NotFound();
            }

            // Read as the client's own site would, so only its published posts' pictures are found.
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), new ClaimsPrincipal());
            if (await scope.ServiceProvider.GetRequiredService<SitePosts>().OpenImageAsync(imageId, size == PostImages.Thumbnail, includeDrafts: false, http.RequestAborted) is not { } picture)
            {
                return Results.NotFound();
            }

            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.CacheControl = NoStore;
            return Results.Stream(picture, "image/jpeg");
        });

        preview.MapGet("/{name}", async (Guid clientId, string token, string name, BrandingPreviews previews, IFileStorage files, HttpContext http) =>
        {
            if (previews.Find(clientId, token) is not { } draft || ThemeAssets.FromFileName(name) is not { } image
                || !draft.Pictures.TryGetValue(image, out var picture))
            {
                return Results.NotFound();
            }

            if (picture.Upload is { } upload)
            {
                http.Response.Headers.XContentTypeOptions = "nosniff";
                http.Response.Headers.CacheControl = NoStore;
                return Results.Bytes(upload.Content, upload.Type.ContentType);
            }

            return await ThemeAssets.PictureAsync(picture.StoredKey, files, http, NoStore);
        });

        return endpoints;
    }

    /// <summary>
    /// Reads the site as the client's own pages would: in a scope set to that client, so the query filters and
    /// row-level security apply as usual and no system access is needed.
    /// </summary>
    private static async Task<SiteOverview?> LoadSiteAsync(IServiceScopeFactory scopes, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), new ClaimsPrincipal());
        return await scope.ServiceProvider.GetRequiredService<SiteDirectory>().LoadAsync(cancellationToken);
    }
}
