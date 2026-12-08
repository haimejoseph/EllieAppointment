using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Email;

/// <summary>
/// How the app sends email: the message is stored and a background worker sends it straight after, retrying
/// temporary failures. Returning means the email is safely queued, not that it has been delivered.
/// </summary>
public interface IEmailOutbox
{
    /// <param name="message">The email.</param>
    /// <param name="kind">What it is for; codes and account links are sent ahead of the rest.</param>
    /// <param name="cancellationToken">Cancels the queueing.</param>
    /// <param name="sendBefore">When the email stops being of use (a code's hold, a reminder's start); null for never.</param>
    Task QueueAsync(EmailMessage message, EmailKind kind, CancellationToken cancellationToken, DateTimeOffset? sendBefore = null);
}

/// <summary>Wakes the sending worker when an email is queued, so a code does not wait for the next poll.</summary>
public interface IOutboxSignal
{
    Task EmailQueuedAsync(CancellationToken cancellationToken);
}

/// <param name="SentToday">Sent since midnight UTC, the provider's day.</param>
/// <param name="Waiting">Queued and not yet sent, retries included.</param>
/// <param name="FailedRecently">Given up on in the last 7 days.</param>
/// <param name="DailyWarningAt">The day's count that triggers the warning.</param>
public sealed record OutboxSummary(int SentToday, int Waiting, int FailedRecently, int DailyWarningAt);

/// <summary>
/// The outbox table, which spans every client and holds working codes and links until they are sent, so only system
/// data access reaches it.
/// </summary>
public interface IOutboxStore
{
    Task AddAsync(OutboxEmail email, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the most urgent email that is due at <paramref name="now"/> (codes first, then oldest first), lets
    /// <paramref name="process"/> send it and record the outcome, and saves. A locked email is skipped, so two workers
    /// never send the same one; if the app stops mid-send the lock goes and the email is tried again.
    /// </summary>
    /// <returns>False when nothing is due.</returns>
    Task<bool> ProcessNextAsync(DateTimeOffset now, Func<OutboxEmail, Task> process, CancellationToken cancellationToken);

    Task<int> CountSentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Whether an email of <paramref name="kind"/> was queued since <paramref name="since"/>.</summary>
    Task<bool> AnyQueuedSinceAsync(EmailKind kind, DateTimeOffset since, CancellationToken cancellationToken);

    Task<int> CountWaitingAsync(CancellationToken cancellationToken);

    Task<int> CountFailedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Deletes finished emails (already wiped of content) finished before <paramref name="before"/>.</summary>
    Task<int> DeleteFinishedBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken);
}
