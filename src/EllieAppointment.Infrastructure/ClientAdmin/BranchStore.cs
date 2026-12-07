using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Infrastructure.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.ClientAdmin;

/// <summary>
/// One client's data access (query filters and row-level security for the signed-in user's client). A new context
/// per call, because interactive screens live long.
/// </summary>
internal sealed class BranchStore(IDbContextFactory<AppDbContext> dbContextFactory, TimeProvider timeProvider) : IBranchStore
{
    public async Task<IReadOnlyList<BranchDetails>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Branches.AsNoTracking()
            .OrderByDescending(branch => branch.IsActive).ThenBy(branch => branch.Name)
            .Select(branch => new BranchDetails(
                branch.Id, branch.Name, branch.Slug, branch.AddressLine, branch.City, branch.Province, branch.PostalCode, branch.Phone, branch.Email, branch.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<string> ClientNameAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Clients.Select(client => client.Name).SingleAsync(cancellationToken);
    }

    public async Task<Result> UpdateAsync(Func<ClientBranches, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (context.ClientId is not { } clientId || await context.Clients.SingleOrDefaultAsync(cancellationToken) is not { } client)
        {
            return Result.Failure("Your business could not be found. Sign in again.");
        }

        var branches = new ClientBranches(
            clientId,
            client.BranchLimit,
            await context.Branches.ToListAsync(cancellationToken),
            await AppointmentQueries.UpcomingByBranchAsync(context, timeProvider.GetUtcNow(), cancellationToken));
        var result = change(branches);
        if (!result.Succeeded)
        {
            return result;
        }

        context.Branches.AddRange(branches.Added);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure("Another branch just took that web address. Choose another.");
        }
    }

    public async Task<IReadOnlyList<ManagerAssignment>> ListAssignmentsAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.BranchManagerAssignments.AsNoTracking()
            .Select(assignment => new ManagerAssignment(assignment.UserId, assignment.BranchId))
            .ToListAsync(cancellationToken);
    }

    public async Task SetManagerBranchesAsync(Guid userId, IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var current = await context.BranchManagerAssignments.Where(assignment => assignment.UserId == userId).ToListAsync(cancellationToken);
        var wanted = branchIds.ToHashSet();

        context.BranchManagerAssignments.RemoveRange(current.Where(assignment => !wanted.Contains(assignment.BranchId)));
        var now = timeProvider.GetUtcNow();
        context.BranchManagerAssignments.AddRange(wanted
            .Where(branchId => current.All(assignment => assignment.BranchId != branchId))
            .Select(branchId => new BranchManagerAssignment(userId, branchId, now)));
        await context.SaveChangesAsync(cancellationToken);
    }
}
