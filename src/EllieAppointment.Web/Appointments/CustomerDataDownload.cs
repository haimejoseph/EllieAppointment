using System.Text.Encodings.Web;
using System.Text.Json;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Web.Accounts;

namespace EllieAppointment.Web.Appointments;

/// <summary>
/// A copy of everything held about one customer, for their access request, as a readable JSON file. Owner only;
/// never kept by the browser.
/// </summary>
public static class CustomerDataDownload
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,

        // Readable names (ñ, é) in a downloaded file; it is never shown as a page, so no HTML escaping is needed.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Href(Guid customerId) => $"/admin/customers/{customerId}/data.json";

    public static IEndpointRouteBuilder MapCustomerDataDownload(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/customers/{customerId:guid}/data.json", async (Guid customerId, CustomerDataHandler handler, TimeProvider timeProvider, HttpContext http, CancellationToken cancellationToken) =>
        {
            var export = await handler.ExportAsync(customerId, cancellationToken);
            if (!export.Succeeded)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "no-store";
            return Results.File(
                JsonSerializer.SerializeToUtf8Bytes(export.Value, _json),
                "application/json; charset=utf-8",
                $"customer-data-{timeProvider.GetUtcNow():yyyy-MM-dd}.json");
        }).RequireAuthorization(AdminPolicies.Owner);

        return endpoints;
    }
}
