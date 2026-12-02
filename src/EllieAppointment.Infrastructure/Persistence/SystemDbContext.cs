using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Every client's data, without client filters, through the system database role. Only for work that is not
/// inside one client: finding the client for a hostname, sign-in, super-admin, background jobs, development seed.
/// Get it from <see cref="ISystemDbContextFactory"/>; an architecture test lists the classes allowed to use it.
/// Code here must say which client each new row is for.
/// </summary>
public sealed class SystemDbContext(DbContextOptions<SystemDbContext> options) : AppDbContextBase(options)
{
    protected override void PrepareAddedClientOwnedEntity(ClientOwnedEntity entity)
    {
        if (entity.ClientId == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"A new {entity.GetType().Name} saved through system access needs a client: call AssignToClient first.");
        }
    }

    protected override void PrepareAddedClient(Client client)
    {
    }

    protected override void PrepareAddedUser(AppUser user)
    {
    }
}
