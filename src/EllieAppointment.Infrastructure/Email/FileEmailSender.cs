using System.Net;
using EllieAppointment.Application.Email;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Infrastructure.Email;

/// <summary>
/// Local development: saves each email as an HTML file (the headers on top, then the body) instead of sending it,
/// so sign-in and invite links can be opened from the folder without a real mailbox.
/// </summary>
internal sealed class FileEmailSender(
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<FileEmailSender> logger) : IEmailSender
{
    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var directory = Path.GetFullPath(options.Value.File.Directory, environment.ContentRootPath);
        Directory.CreateDirectory(directory);

        var id = Guid.NewGuid().ToString("N")[..8];
        var path = Path.Combine(directory, $"{timeProvider.GetUtcNow():yyyyMMdd-HHmmss}-{id}.html");

        var headers = $"""
            <table style="font:13px monospace;background:#f4f4f4;padding:8px;margin-bottom:16px;width:100%">
            <tr><td>From</td><td>{WebUtility.HtmlEncode(options.Value.FromFor(message.SenderName))}</td></tr>
            <tr><td>To</td><td>{WebUtility.HtmlEncode(message.To)}</td></tr>
            <tr><td>Reply-To</td><td>{WebUtility.HtmlEncode(message.ReplyTo ?? "")}</td></tr>
            <tr><td>Subject</td><td>{WebUtility.HtmlEncode(message.Subject)}</td></tr>
            </table>
            """;

        await File.WriteAllTextAsync(path, headers + message.HtmlBody, cancellationToken);
        logger.LogInformation("Email saved to {EmailFile}", path);
        return EmailSendResult.Sent(id);
    }
}
