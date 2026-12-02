using EllieAppointment.Application.Audit;
using EllieAppointment.Domain.Audit;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Audit;

/// <summary>
/// System access, because entries are written for super-admin work across clients and read only by the
/// super-admin. The table is append-only in the database.
/// </summary>
internal sealed class AuditLog(ISystemDbContextFactory systemDbContextFactory, ICurrentAdmin currentAdmin, TimeProvider timeProvider) : IAuditLog
{
    public async Task RecordAsync(Guid? clientId, string action, string summary, Guid? targetId, CancellationToken cancellationToken, CurrentAdminInfo? actor = null)
    {
        actor ??= await currentAdmin.GetAsync();
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        context.AuditEntries.Add(new AuditEntry(timeProvider.GetUtcNow(), actor?.UserId, actor?.FullName ?? "System", clientId, action, summary, targetId));
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditEntryInfo>> ListAsync(Guid? clientId, int limit, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var entries = context.AuditEntries.AsNoTracking();
        if (clientId is { } id)
        {
            entries = entries.Where(entry => entry.ClientId == id);
        }

        return await entries
            .OrderByDescending(entry => entry.OccurredUtc)
            .Take(Math.Clamp(limit, 1, 1000))
            .Select(entry => new AuditEntryInfo(
                entry.OccurredUtc,
                entry.ActorName,
                entry.ClientId,
                context.Clients.Where(client => client.Id == entry.ClientId).Select(client => client.Name).FirstOrDefault(),
                entry.Action,
                entry.Summary))
            .ToListAsync(cancellationToken);
    }
}
