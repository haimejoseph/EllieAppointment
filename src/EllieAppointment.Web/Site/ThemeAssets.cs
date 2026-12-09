using System.Text;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Posts;

namespace EllieAppointment.Web.Site;

/// <summary>The addresses of a site's stylesheet and pictures.</summary>
/// <param name="Stylesheet">The client's colors as CSS variables.</param>
/// <param name="Logo">Or null without a logo.</param>
/// <param name="Hero">Or null without a hero picture.</param>
/// <param name="About">Or null without an about picture.</param>
/// <param name="PostPictures">Where post pictures are served, without a trailing slash.</param>
public sealed record SiteMedia(string Stylesheet, string? Logo, string? Hero, string? About, string PostPictures)
{
    public string PostPicture(Guid imageId, bool thumbnail = false) => PostImages.Url(PostPictures, imageId, thumbnail);

    public string? Of(BrandingImage image) => image switch
    {
        BrandingImage.Logo => Logo,
        BrandingImage.Hero => Hero,
        _ => About,
    };

    /// <param name="look">The site's look.</param>
    /// <param name="basePath">Where the stylesheet and pictures are served, without a trailing slash.</param>
    /// <param name="query">Added to every address; the version makes browsers fetch new files after a save.</param>
    /// <param name="postPictures">Where post pictures are served; the live address unless set.</param>
    public static SiteMedia For(SiteLook look, string basePath, string query, string postPictures = PostImages.BasePath)
    {
        string? Picture(BrandingImage image) => look.Has(image) ? $"{basePath}/{ThemeAssets.FileName(image)}?{query}" : null;
        return new SiteMedia(
            $"{basePath}/{ThemeAssets.StylesheetFile}?{query}", Picture(BrandingImage.Logo), Picture(BrandingImage.Hero), Picture(BrandingImage.About), postPictures);
    }
}

/// <summary>
/// Serves the current client's <c>/theme/theme.css</c> and branding pictures, on the client's own site only. The
/// addresses carry the theme's version, so they can be cached for a long time; each client's site is its own host,
/// so browsers and proxies never mix two clients' files.
/// </summary>
public static class ThemeAssets
{
    public const string BasePath = "/theme";
    public const string StylesheetFile = "theme.css";

    private const string LongCache = "public, max-age=31536000, immutable";

    public static SiteMedia Live(SiteLook look) => SiteMedia.For(look, BasePath, $"v={Uri.EscapeDataString(look.Version)}");

    public static string FileName(BrandingImage image) => image switch
    {
        BrandingImage.Logo => "logo",
        BrandingImage.Hero => "hero",
        _ => "about",
    };

    public static BrandingImage? FromFileName(string name) =>
        Enum.GetValues<BrandingImage>().Cast<BrandingImage?>().FirstOrDefault(image => FileName(image!.Value) == name);

    /// <summary>The colors of <paramref name="palette"/> as the CSS variables <c>site.css</c> uses.</summary>
    public static string Stylesheet(ThemePalette palette)
    {
        var css = new StringBuilder(":root {\n");
        void Add(string name, HexColor color) => css.Append("    --site-color-").Append(name).Append(": ").Append(color).Append(";\n");
        Add("primary", palette.Primary);
        Add("primary-hover", palette.PrimaryHover);
        Add("on-primary", palette.OnPrimary);
        Add("primary-edge", palette.PrimaryEdge);
        Add("link", palette.Link);
        Add("text", palette.Text);
        Add("muted", palette.Muted);
        Add("background", palette.Background);
        Add("surface", palette.Surface);
        Add("accent-soft", palette.Soft);
        Add("border", palette.Border);
        Add("field-border", palette.FieldBorder);
        return css.Append("}\n").ToString();
    }

    /// <summary>Sends a stored picture with the type its file was saved as.</summary>
    public static async Task<IResult> PictureAsync(string? key, IFileStorage files, HttpContext http, string cacheControl)
    {
        if (key is null || await files.OpenReadAsync(key, http.RequestAborted) is not { } content)
        {
            return Results.NotFound();
        }

        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.CacheControl = cacheControl;
        return Results.Stream(content, ContentType(key));
    }

    public static string ContentType(string key) =>
        key.EndsWith(FileTypes.Png.Extension, StringComparison.Ordinal) ? FileTypes.Png.ContentType : FileTypes.Jpeg.ContentType;

    public static IEndpointRouteBuilder MapThemeAssets(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{BasePath}/{StylesheetFile}", async (ClientContext client, IThemeStore themes, HttpContext http) =>
        {
            if (client.HostKind != HostKind.Client || await themes.LoadAsync(http.RequestAborted) is not { } theme)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = LongCache;
            return Results.Text(Stylesheet(ThemePalette.From(theme.Colors)), "text/css; charset=utf-8");
        });

        endpoints.MapGet($"{BasePath}/{{name}}", async (string name, ClientContext client, IThemeStore themes, IFileStorage files, HttpContext http) =>
        {
            if (client.HostKind != HostKind.Client || FromFileName(name) is not { } image)
            {
                return Results.NotFound();
            }

            return await PictureAsync(await themes.FindImageKeyAsync(image, http.RequestAborted), files, http, LongCache);
        });

        return endpoints;
    }
}
