using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using EllieAppointment.Application.Email;

namespace EllieAppointment.Infrastructure.Tests;

internal sealed partial class RecordingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> To(string address) => _sent.Where(message => message.To == address).ToList();

    public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.FromResult(EmailSendResult.Sent(null));
    }

    /// <summary>The first link in the newest email to <paramref name="address"/>.</summary>
    public Uri LastLinkTo(string address) => new(Link().Match(To(address).Last().TextBody).Value);

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex Link();
}
