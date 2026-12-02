using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Accounts;

/// <summary>
/// Whether a user's business currently allows its owner and branch managers in. Runs at sign-in and on every session
/// check, before a client is set for the request, so it uses system access and reads only the client's status.
/// </summary>
public sealed class ClientAccessChecker(ISystemDbContextFactory systemDbContextFactory)
{
    /// <returns>True for the super-admin and for users of an active client.</returns>
    public async Task<bool> MayUseAdminAsync(AppUser user, CancellationToken cancellationToken)
    {
        if (user.ClientId is not { } clientId)
        {
            return true;
        }

        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var status = await context.Clients
            .Where(client => client.Id == clientId)
            .Select(client => (ClientStatus?)client.Status)
            .SingleOrDefaultAsync(cancellationToken);

        return status == ClientStatus.Active;
    }
}
