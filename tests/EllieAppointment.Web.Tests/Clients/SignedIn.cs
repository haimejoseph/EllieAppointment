using System.Security.Claims;
using EllieAppointment.Web.Clients;

namespace EllieAppointment.Web.Tests.Clients;

internal static class SignedIn
{
    public static ClaimsPrincipal UserOf(Guid clientId) =>
        new(new ClaimsIdentity([new Claim(ClientClaims.ClientId, clientId.ToString())], authenticationType: "Test"));

    public static ClaimsPrincipal Anonymous { get; } = new(new ClaimsIdentity());
}
