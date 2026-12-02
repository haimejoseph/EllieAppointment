using EllieAppointment.Application.Hosting;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Hosting;

/// <summary>
/// System access, because the client is not known yet: this lookup is what decides it.
/// </summary>
internal sealed class ClientHostLookup(ISystemDbContextFactory systemDbContextFactory) : IClientHostLookup
{
    public async Task<Guid?> FindClientIdByVerifiedHostnameAsync(string hostname, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);

        return await context.ClientDomains
            .Where(domain => domain.Hostname == hostname && domain.IsVerified)
            .Select(domain => (Guid?)domain.ClientId)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
