using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Tests.Email;

/// <param name="Message">The email.</param>
/// <param name="Kind">What it is for.</param>
/// <param name="SendBefore">When it stops being of use.</param>
internal sealed record QueuedEmail(EmailMessage Message, EmailKind Kind, DateTimeOffset? SendBefore);

/// <summary>Every email queued by a handler, in order.</summary>
internal sealed partial class RecordingOutbox : IEmailOutbox
{
    private readonly ConcurrentQueue<QueuedEmail> _queued = new();

    public IReadOnlyList<QueuedEmail> Queued => [.. _queued];

    public IReadOnlyList<EmailMessage> Sent => [.. _queued.Select(email => email.Message)];

    public void Clear() => _queued.Clear();

    public Task QueueAsync(EmailMessage message, EmailKind kind, CancellationToken cancellationToken, DateTimeOffset? sendBefore = null)
    {
        _queued.Enqueue(new QueuedEmail(message, kind, sendBefore));
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> To(string address) => Sent.Where(message => message.To == address).ToList();

    public IReadOnlyList<QueuedEmail> QueuedTo(string address) => Queued.Where(email => email.Message.To == address).ToList();

    /// <summary>The code in the newest code email to <paramref name="address"/>.</summary>
    public string LastCodeTo(string address) => CodeLine().Match(To(address).Last(message => message.Subject.Contains("is your code")).TextBody).Value;

    [GeneratedRegex(@"(?m)^[0-9]{6}$")]
    private static partial Regex CodeLine();
}

/// <summary>The outbox table in memory; like the real one, it hands out the most urgent due email first.</summary>
internal sealed class FakeOutboxStore : IOutboxStore
{
    public List<OutboxEmail> Emails { get; } = [];

    public Task AddAsync(OutboxEmail email, CancellationToken cancellationToken)
    {
        Emails.Add(email);
        return Task.CompletedTask;
    }

    public async Task<bool> ProcessNextAsync(DateTimeOffset now, Func<OutboxEmail, Task> process, CancellationToken cancellationToken)
    {
        var next = Emails.Where(email => email.IsDue(now)).OrderBy(email => email.Priority).ThenBy(email => email.NextAttemptUtc).ThenBy(email => email.Id).FirstOrDefault();
        if (next is null)
        {
            return false;
        }

        await process(next);
        return true;
    }

    public Task<int> CountSentSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        Task.FromResult(Emails.Count(email => email.SentUtc >= since));

    public Task<bool> AnyQueuedSinceAsync(EmailKind kind, DateTimeOffset since, CancellationToken cancellationToken) =>
        Task.FromResult(Emails.Any(email => email.Kind == kind && email.CreatedUtc >= since));

    public Task<int> CountWaitingAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Emails.Count(email => email.Status == OutboxStatus.Pending));

    public Task<int> CountFailedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        Task.FromResult(Emails.Count(email => email.Status == OutboxStatus.Failed && email.FinishedUtc >= since));

    public Task<int> DeleteFinishedBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        Task.FromResult(Emails.RemoveAll(email => email.Status != OutboxStatus.Pending && email.FinishedUtc < before));
}

/// <summary>The provider: answers with <see cref="NextResults"/> in turn, then accepts everything.</summary>
internal sealed class ScriptedEmailSender : IEmailSender
{
    public Queue<Func<EmailMessage, EmailSendResult>> NextResults { get; } = new();

    public List<EmailMessage> Received { get; } = [];

    public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        Received.Add(message);
        return Task.FromResult(NextResults.TryDequeue(out var result) ? result(message) : EmailSendResult.Sent($"re_{Received.Count}"));
    }
}
