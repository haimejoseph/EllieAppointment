using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using EllieAppointment.Application.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Infrastructure.Email;

/// <summary>
/// Sends through the Resend HTTP API (<c>POST /emails</c>). Called over plain HTTP rather than through Resend's SDK,
/// to keep the dependency list short. Logs never include the recipient or the content.
/// </summary>
internal sealed class ResendEmailSender(HttpClient httpClient, IOptions<EmailOptions> options, ILogger<ResendEmailSender> logger) : IEmailSender
{
    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var request = new SendRequest(options.Value.FromFor(message.SenderName), [message.To], message.Subject, message.HtmlBody, message.TextBody, message.ReplyTo);
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "emails") { Content = JsonContent.Create(request) };

        // Resend keeps the key for 24 hours and answers a repeat with the first result instead of sending again.
        if (message.IdempotencyKey is { } key)
        {
            httpRequest.Headers.Add("Idempotency-Key", key);
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(httpRequest, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Resend could not be reached");
            return EmailSendResult.Failed("Resend could not be reached.", isTransient: true);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Resend did not answer in time");
            return EmailSendResult.Failed("Resend did not answer in time.", isTransient: true);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                var sent = await ReadAsync<SendResponse>(response, cancellationToken);
                logger.LogInformation("Email sent through Resend as {ProviderMessageId}", sent?.Id);
                return EmailSendResult.Sent(sent?.Id);
            }

            // Only the error name is kept: Resend's message text can quote the recipient's address.
            var error = await ReadAsync<ErrorResponse>(response, cancellationToken);
            var statusCode = (int)response.StatusCode;
            // 409: the same key is still being handled by an earlier try.
            var isTransient = statusCode >= 500 || response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout or HttpStatusCode.Conflict;

            logger.LogWarning("Resend refused an email: {StatusCode} {ErrorName}", statusCode, error?.Name);
            return EmailSendResult.Failed($"Resend answered {statusCode} ({error?.Name ?? "no details"}).", isTransient);
        }
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private sealed record SendRequest(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string[] To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("html")] string Html,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("reply_to"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReplyTo);

    private sealed record SendResponse([property: JsonPropertyName("id")] string? Id);

    private sealed record ErrorResponse([property: JsonPropertyName("name")] string? Name);
}
