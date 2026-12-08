using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Infrastructure.Email;

public enum EmailProvider
{
    /// <summary>Sends through the Resend HTTP API. Needs <c>Email:Resend:ApiKey</c>.</summary>
    Resend,

    /// <summary>Saves each email as an HTML file to open in a browser. For local development.</summary>
    File,
}

/// <summary>The <c>Email</c> configuration section, checked at startup.</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    public EmailProvider Provider { get; set; } = EmailProvider.Resend;

    /// <summary>The sender, with or without a display name: <c>EllieAppointment &lt;no-reply@example.com&gt;</c>.</summary>
    public string From { get; set; } = "";

    public ResendSettings Resend { get; set; } = new();

    /// <summary>
    /// The From header: <see cref="From"/>'s address, shown with <paramref name="senderName"/> when there is one
    /// (already cleaned by <c>EmailMessage</c>), else with <see cref="From"/>'s own name.
    /// </summary>
    public string FromFor(string? senderName) =>
        senderName is { Length: > 0 } && MailAddress.TryCreate(From, out var address)
            ? $"\"{senderName}\" <{address.Address}>"
            : From;

    public FileSettings File { get; set; } = new();

    public sealed class ResendSettings
    {
        /// <summary>A secret: user-secrets locally, an environment variable on the server.</summary>
        public string ApiKey { get; set; } = "";

        public Uri BaseAddress { get; set; } = new("https://api.resend.com/");
    }

    public sealed class FileSettings
    {
        /// <summary>Relative to the app's content root, never under <c>wwwroot</c>.</summary>
        public string Directory { get; set; } = "App_Data/emails";
    }
}

internal sealed class EmailOptionsValidator : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        var failures = new List<string>();

        if (!MailAddress.TryCreate(options.From, out _))
        {
            failures.Add($"{EmailOptions.Section}:From must be an email address, optionally with a display name.");
        }

        if (options.Provider == EmailProvider.Resend && string.IsNullOrWhiteSpace(options.Resend.ApiKey))
        {
            failures.Add(
                $"{EmailOptions.Section}:Resend:ApiKey is not set. Locally, set {EmailOptions.Section}:Provider to File or " +
                "add the key to user-secrets; on the server, set the Email__Resend__ApiKey environment variable.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
