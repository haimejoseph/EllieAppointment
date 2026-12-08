using EllieAppointment.Application.Email;

namespace EllieAppointment.Application.Appointments;

/// <param name="Appointments">Requests whose code was never entered.</param>
/// <param name="Inquiries">Taken times and contact messages.</param>
public sealed record PurgedRequests(int Appointments, int Inquiries);

/// <summary>Deletes old unfinished requests of every client. A background job, so it works across clients.</summary>
public interface IRetentionStore
{
    /// <summary>
    /// Deletes appointments that never became confirmed (Unverified or Expired) and inquiries created before
    /// <paramref name="createdBefore"/>. Confirmed, completed, cancelled, and missed appointments are history and stay.
    /// </summary>
    Task<PurgedRequests> PurgeUnfinishedAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps unfinished requests and inquiries only as long as the privacy notice says, and the outbox's records of
/// finished emails (already without content) for <see cref="FinishedEmailDays"/> days, enough for the daily count
/// and the super-admin's recent failures.
/// </summary>
public sealed class RetentionHandler(IRetentionStore store, IOutboxStore outboxStore, RetentionSettings settings, TimeProvider timeProvider)
{
    public const int FinishedEmailDays = 30;

    public Task<PurgedRequests> PurgeAsync(CancellationToken cancellationToken) =>
        store.PurgeUnfinishedAsync(timeProvider.GetUtcNow().AddMonths(-Math.Max(1, settings.UnfinishedRequestMonths)), cancellationToken);

    public Task<int> PurgeFinishedEmailsAsync(CancellationToken cancellationToken) =>
        outboxStore.DeleteFinishedBeforeAsync(timeProvider.GetUtcNow().AddDays(-FinishedEmailDays), cancellationToken);
}
