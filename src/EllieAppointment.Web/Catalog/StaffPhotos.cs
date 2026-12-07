using EllieAppointment.Application.Catalog;

namespace EllieAppointment.Web.Catalog;

/// <summary>
/// Serves staff photos. The client comes from the request (the host on a client's site, the signed-in user on the
/// admin address), so a photo is found only for that client's own staff.
/// </summary>
public static class StaffPhotos
{
    private const string Path = "/media/staff";

    /// <param name="staffId">The staff member.</param>
    /// <param name="version">Changes with every new photo, so browsers fetch the new one instead of a cached copy.</param>
    public static string Url(Guid staffId, string version) => $"{Path}/{staffId}?v={Uri.EscapeDataString(version)}";

    public static IEndpointRouteBuilder MapStaffPhotos(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{Path}/{{staffId:guid}}", async (Guid staffId, StaffHandler staff, HttpContext http, CancellationToken cancellationToken) =>
        {
            if (await staff.OpenPhotoAsync(staffId, cancellationToken) is not { } photo)
            {
                return Results.NotFound();
            }

            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.Stream(photo, "image/jpeg");
        });

        return endpoints;
    }
}
