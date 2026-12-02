using EllieAppointment.Application.Hosting;

namespace EllieAppointment.Web.Tests.Clients;

internal sealed class FakeHostLookup : Dictionary<string, Guid>, IClientHostLookup
{
    public Task<ClientHostMatch?> FindByVerifiedHostnameAsync(string hostname, CancellationToken cancellationToken) =>
        Task.FromResult(TryGetValue(hostname, out var clientId) ? new ClientHostMatch(clientId, IsActive: true) : null);

    public ClientHostResolver Resolver() => new(new HostSettings("localhost", "admin.localhost"), this);
}
