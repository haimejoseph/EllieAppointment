using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Infrastructure.Tests;

/// <summary>Every email queued through these services, with its kind, instead of the outbox table.</summary>
internal sealed partial class RecordingEmailOutbox : IEmailOutbox
{
    private readonly ConcurrentQueue<(EmailMessage Message, EmailKind Kind, DateTimeOffset? SendBefore)> _queued = new();

    public IReadOnlyList<EmailMessage> To(string address) => _queued.Where(email => email.Message.To == address).Select(email => email.Message).ToList();

    public IReadOnlyList<(EmailMessage Message, EmailKind Kind, DateTimeOffset? SendBefore)> QueuedTo(string address) =>
        _queued.Where(email => email.Message.To == address).ToList();

    public Task QueueAsync(EmailMessage message, EmailKind kind, CancellationToken cancellationToken, DateTimeOffset? sendBefore = null)
    {
        _queued.Enqueue((message, kind, sendBefore));
        return Task.CompletedTask;
    }

    /// <summary>The first link in the newest email to <paramref name="address"/>.</summary>
    public Uri LastLinkTo(string address) => new(Link().Match(To(address).Last().TextBody).Value);

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex Link();
}
