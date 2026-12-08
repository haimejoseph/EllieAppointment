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

/// <summary>Keeps unfinished requests and inquiries only as long as the privacy notice says.</summary>
public sealed class RetentionHandler(IRetentionStore store, RetentionSettings settings, TimeProvider timeProvider)
{
    public Task<PurgedRequests> PurgeAsync(CancellationToken cancellationToken) =>
        store.PurgeUnfinishedAsync(timeProvider.GetUtcNow().AddMonths(-Math.Max(1, settings.UnfinishedRequestMonths)), cancellationToken);
}
