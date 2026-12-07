using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Appointments;

/// <summary>
/// Reads the current client's admin accounts through the client's own data access: the app role may read its own
/// client's users (not their passwords or authenticator keys, which are in system-only tables).
/// </summary>
internal sealed class AlertRecipients(IDbContextFactory<AppDbContext> dbContextFactory) : IAlertRecipients
{
    public async Task<IReadOnlyList<string>> ForBranchAsync(Guid branchId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var managers = await context.BranchManagerAssignments
            .Where(assignment => assignment.BranchId == branchId)
            .Join(context.Users, assignment => assignment.UserId, user => user.Id, (_, user) => user)
            .Where(user => user.Kind == AccountKind.BranchManager && user.Email != null)
            .Select(user => user.Email!)
            .ToListAsync(cancellationToken);
        if (managers.Count > 0)
        {
            return managers;
        }

        return await context.Users
            .Where(user => user.Kind == AccountKind.Owner && user.Email != null)
            .Select(user => user.Email!)
            .ToListAsync(cancellationToken);
    }
}
