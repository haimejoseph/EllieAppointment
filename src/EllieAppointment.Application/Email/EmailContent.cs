using System.Net;
using System.Text;

namespace EllieAppointment.Application.Email;

/// <summary>
/// Builds the plain-text and HTML bodies of an email together from paragraphs and links. Every value is
/// HTML-encoded, and links must be absolute http or https addresses, so no input can add markup or a script link.
/// </summary>
public sealed class EmailContent
{
    private readonly StringBuilder _text = new();
    private readonly StringBuilder _html = new();

    public EmailContent Paragraph(string text)
    {
        _text.Append(text).Append("\n\n");
        _html.Append("<p style=\"margin:0 0 16px\">")
            .Append(WebUtility.HtmlEncode(text).ReplaceLineEndings("<br>"))
            .Append("</p>\n");
        return this;
    }

    public EmailContent Link(string label, Uri url)
    {
        if (!url.IsAbsoluteUri || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("Email links must be absolute http or https addresses.", nameof(url));
        }

        _text.Append(label).Append(":\n").Append(url.AbsoluteUri).Append("\n\n");
        _html.Append("<p style=\"margin:0 0 16px\"><a href=\"")
            .Append(WebUtility.HtmlEncode(url.AbsoluteUri))
            .Append("\">")
            .Append(WebUtility.HtmlEncode(label))
            .Append("</a></p>\n");
        return this;
    }

    public EmailMessage ToMessage(string to, string subject, string? replyTo = null, string? senderName = null) =>
        new(
            to,
            subject,
            _text.ToString().TrimEnd() + "\n",
            $"""
            <!DOCTYPE html>
            <html lang="en">
            <head><meta charset="utf-8"><title>{WebUtility.HtmlEncode(subject)}</title></head>
            <body style="font-family:Arial,Helvetica,sans-serif;font-size:15px;line-height:1.5;color:#222">
            {_html}</body>
            </html>
            """,
            replyTo,
            senderName);
}
