using System.Globalization;
using System.Text;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Web.Accounts;

namespace EllieAppointment.Web.Appointments;

public static class FollowUpExport
{
    public const string Path = "/admin/follow-ups/export.csv";

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// The follow-up list as CSV, with the screen's filters in the query. It holds customers' contact details, so it is
    /// served only to the client's admins, and only with their branches.
    /// </summary>
    public static IEndpointRouteBuilder MapFollowUpExport(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, async (string? branch, string? from, string? to, FollowUpKind? kind, bool? contacted, FollowUpsHandler handler, TimeProvider timeProvider, HttpContext http, CancellationToken cancellationToken) =>
        {
            if (!DateOnly.TryParseExact(from, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)
                || !DateOnly.TryParseExact(to, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var last))
            {
                return Results.BadRequest();
            }

            Guid? branchId = Guid.TryParse(branch, out var id) ? id : null;
            var csv = await handler.ExportAsync(new FollowUpQuery(branchId, first, last, kind, contacted), cancellationToken);
            http.Response.Headers.CacheControl = "no-store";

            // The byte-order mark makes Excel read the file as UTF-8 (names with ñ, for example).
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"follow-ups-{timeProvider.GetUtcNow():yyyy-MM-dd}.csv");
        }).RequireAuthorization(AdminPolicies.ClientAdmin);

        return endpoints;
    }

    public static string Href(Guid? branchId, DateOnly from, DateOnly to, FollowUpKind? kind, bool? contacted)
    {
        var query = new List<string>
        {
            $"from={from.ToString(DateFormat, CultureInfo.InvariantCulture)}",
            $"to={to.ToString(DateFormat, CultureInfo.InvariantCulture)}",
        };
        if (branchId is { } branch)
        {
            query.Add($"branch={branch}");
        }

        if (kind is { } chosen)
        {
            query.Add($"kind={chosen}");
        }

        if (contacted is { } value)
        {
            query.Add($"contacted={(value ? "true" : "false")}");
        }

        return $"{Path}?{string.Join('&', query)}";
    }
}
