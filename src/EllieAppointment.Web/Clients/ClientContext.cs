using System.Security.Claims;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Hosting;

namespace EllieAppointment.Web.Clients;

/// <summary>
/// The current client for one request or one interactive circuit (both are DI scopes), set once at the start:
/// by <see cref="ClientResolutionMiddleware"/> for a request, by <see cref="ClientCircuitHandler"/> for a circuit.
/// Until then, and whenever no client applies, <see cref="ClientId"/> is null and client data stays hidden.
/// </summary>
public sealed class ClientContext : IClientContext
{
    public bool IsInitialized { get; private set; }

    public HostKind HostKind { get; private set; } = HostKind.Unknown;

    public Guid? ClientId { get; private set; }

    /// <summary>False on the site of a suspended or cancelled client.</summary>
    public bool IsClientActive { get; private set; } = true;

    /// <summary>
    /// A client's own hostname decides the client, whoever is signed in. On the admin address the client comes
    /// from the signed-in user. Elsewhere there is no client.
    /// </summary>
    public void Initialize(HostResolution host, ClaimsPrincipal user)
    {
        if (IsInitialized)
        {
            throw new InvalidOperationException("The client context is set once per request or circuit.");
        }

        HostKind = host.Kind;
        IsClientActive = host.IsClientActive;
        ClientId = host.Kind switch
        {
            HostKind.Client => host.ClientId,
            HostKind.Admin => ClientClaims.FindClientId(user),
            _ => null,
        };
        IsInitialized = true;
    }
}
