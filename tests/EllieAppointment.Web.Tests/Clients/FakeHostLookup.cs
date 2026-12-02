using EllieAppointment.Application.Hosting;

namespace EllieAppointment.Web.Tests.Clients;

internal sealed class FakeHostLookup : Dictionary<string, Guid>, IClientHostLookup
{
    public Task<Guid?> FindClientIdByVerifiedHostnameAsync(string hostname, CancellationToken cancellationToken) =>
        Task.FromResult(TryGetValue(hostname, out var clientId) ? clientId : (Guid?)null);

    public ClientHostResolver Resolver() => new(new HostSettings("localhost", "admin.localhost"), this);
}
