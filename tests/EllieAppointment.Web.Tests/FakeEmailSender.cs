using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using EllieAppointment.Application.Email;

namespace EllieAppointment.Web.Tests;

public sealed partial class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> Sent => [.. _sent];

    public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.FromResult(EmailSendResult.Sent(Guid.NewGuid().ToString()));
    }

    public IReadOnlyList<EmailMessage> To(string address) => Sent.Where(message => message.To == address).ToList();

    /// <summary>The path and query of the first link in the newest email to <paramref name="address"/>.</summary>
    public string LastLinkTo(string address)
    {
        var message = To(address).Should().NotBeEmpty().And.Subject.Last();
        var url = Link().Match(message.TextBody).Value;
        return new Uri(url).PathAndQuery;
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex Link();
}
