using EllieAppointment.Application.Email;
using EllieAppointment.Domain.Email;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Email;

/// <summary>
/// The outbox through system data access: it spans every client, is filled from public pages, the admin area, and
/// background jobs alike, and holds working codes and links, so the app role has no access to it at all.
/// </summary>
internal sealed class OutboxStore(ISystemDbContextFactory contextFactory) : IOutboxStore
{
    public async Task AddAsync(OutboxEmail email, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.OutboxEmails.Add(email);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> ProcessNextAsync(DateTimeOffset now, Func<OutboxEmail, Task> process, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // The row stays locked while it is sent, so another worker skips it rather than sending it twice.
        var ids = await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM email_outbox
                WHERE status = 'Pending' AND next_attempt_utc <= {now}
                ORDER BY priority, next_attempt_utc, id
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return false;
        }

        var email = await context.OutboxEmails.SingleAsync(row => row.Id == ids[0], cancellationToken);
        await process(email);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<int> CountSentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.OutboxEmails.CountAsync(email => email.SentUtc >= since, cancellationToken);
    }

    public async Task<bool> AnyQueuedSinceAsync(EmailKind kind, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.OutboxEmails.AnyAsync(email => email.Kind == kind && email.CreatedUtc >= since, cancellationToken);
    }

    public async Task<int> CountWaitingAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.OutboxEmails.CountAsync(email => email.Status == OutboxStatus.Pending, cancellationToken);
    }

    public async Task<int> CountFailedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.OutboxEmails.CountAsync(email => email.Status == OutboxStatus.Failed && email.FinishedUtc >= since, cancellationToken);
    }

    public async Task<int> DeleteFinishedBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.OutboxEmails
            .Where(email => email.Status != OutboxStatus.Pending && email.FinishedUtc < before)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
