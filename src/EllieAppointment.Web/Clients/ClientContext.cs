using EllieAppointment.Application.Clients;

namespace EllieAppointment.Web.Clients;

/// <summary>
/// The current client for one request or one interactive circuit (both are DI scopes). It starts with no client.
/// </summary>
public sealed class ClientContext : IClientContext
{
    public Guid? ClientId { get; private set; }
}
