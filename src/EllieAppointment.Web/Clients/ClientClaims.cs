using System.Security.Claims;

namespace EllieAppointment.Web.Clients;

/// <summary>
/// The claim that ties a signed-in owner or branch manager to their client. Sign-in (Phase 2) adds it.
/// </summary>
public static class ClientClaims
{
    public const string ClientId = "ellie:client_id";

    public static Guid? FindClientId(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && Guid.TryParse(user.FindFirstValue(ClientId), out var clientId)
        && clientId != Guid.Empty
            ? clientId
            : null;
}
