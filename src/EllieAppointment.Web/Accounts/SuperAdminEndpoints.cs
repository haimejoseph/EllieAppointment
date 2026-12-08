using System.Text;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Application.SuperAdmin.Payments;

namespace EllieAppointment.Web.Accounts;

public static class SuperAdminEndpoints
{
    /// <summary>
    /// File downloads for the super-admin area: payment receipts, the payments CSV, and a client's data export.
    /// Receipts and exports are private files, so they are served only here, after the super-admin policy, never
    /// from a public folder.
    /// </summary>
    public static IEndpointRouteBuilder MapSuperAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var superAdmin = endpoints.MapGroup(AdminAreas.SuperHome).RequireAuthorization(AdminPolicies.SuperAdmin);

        superAdmin.MapGet("/payments/{paymentId:guid}/receipt", async (Guid paymentId, PaymentsHandler payments, HttpContext http, CancellationToken cancellationToken) =>
        {
            var receipt = await payments.OpenReceiptAsync(paymentId, cancellationToken);
            if (!receipt.Succeeded)
            {
                return Results.NotFound();
            }

            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(receipt.Value!.Content, receipt.Value.ContentType, receipt.Value.FileName);
        });

        superAdmin.MapGet("/payments/export.csv", async (Guid? clientId, PaymentsExport export, TimeProvider timeProvider, CancellationToken cancellationToken) =>
        {
            var csv = await export.BuildAsync(clientId, cancellationToken);

            // The byte-order mark makes Excel read the file as UTF-8 (names with ñ, for example).
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"payments-{timeProvider.GetUtcNow():yyyy-MM-dd}.csv");
        });

        superAdmin.MapGet("/clients/{clientId:guid}/export.zip", async (Guid clientId, ClientDataExport export, HttpContext http, CancellationToken cancellationToken) =>
        {
            if (await export.BuildAsync(clientId, cancellationToken) is not { } file)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "no-store";
            return Results.File(file.Content, "application/zip", file.FileName);
        });

        return endpoints;
    }
}
