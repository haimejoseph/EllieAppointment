using EllieAppointment.Application.Clients;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Email;

/// <summary>Stores the email with the current client (if any) and wakes the sending worker.</summary>
public sealed class EmailOutbox(IOutboxStore store, IOutboxSignal signal, IClientContext clientContext, TimeProvider timeProvider) : IEmailOutbox
{
    public async Task QueueAsync(EmailMessage message, EmailKind kind, CancellationToken cancellationToken, DateTimeOffset? sendBefore = null)
    {
        var content = new OutboxContent(message.To, message.Subject, message.TextBody, message.HtmlBody, message.ReplyTo, message.SenderName);
        await store.AddAsync(OutboxEmail.Queue(clientContext.ClientId, kind, content, timeProvider.GetUtcNow(), sendBefore), cancellationToken);
        await signal.EmailQueuedAsync(cancellationToken);
    }
}
