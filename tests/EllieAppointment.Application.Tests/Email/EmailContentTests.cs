using EllieAppointment.Application.Email;

namespace EllieAppointment.Application.Tests.Email;

public sealed class EmailContentTests
{
    [Fact]
    public void Paragraphs_and_links_appear_in_both_bodies()
    {
        var message = new EmailContent()
            .Paragraph("Hello Ana,")
            .Link("Reset your password", new Uri("https://admin.example.com/reset?token=a&b=c"))
            .ToMessage("ana@example.com", "Reset your password");

        message.TextBody.Should().Be("Hello Ana,\n\nReset your password:\nhttps://admin.example.com/reset?token=a&b=c\n");
        message.HtmlBody.Should().Contain("<p style=\"margin:0 0 16px\">Hello Ana,</p>")
            .And.Contain("<a href=\"https://admin.example.com/reset?token=a&amp;b=c\">Reset your password</a>");
    }

    [Fact]
    public void Typed_text_cannot_become_markup()
    {
        var message = new EmailContent()
            .Paragraph("<script>alert(1)</script> & <b>bold</b>")
            .Link("<img src=x onerror=alert(1)>", new Uri("https://example.com/\"><script>"))
            .ToMessage("ana@example.com", "</title><script>alert(1)</script>");

        message.HtmlBody.Should().NotContain("<script").And.NotContain("<b>").And.NotContain("<img")
            .And.Contain("&lt;script&gt;alert(1)&lt;/script&gt; &amp; &lt;b&gt;bold&lt;/b&gt;");
    }

    [Fact]
    public void Line_breaks_in_a_paragraph_are_kept()
    {
        var message = new EmailContent().Paragraph("line one\nline two").ToMessage("ana@example.com", "Subject");

        message.HtmlBody.Should().Contain("line one<br>line two");
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hi")]
    [InlineData("ftp://example.com/file")]
    public void Links_must_be_http_or_https(string url)
    {
        var act = () => new EmailContent().Link("Open", new Uri(url));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Relative_links_are_refused()
    {
        var act = () => new EmailContent().Link("Open", new Uri("/admin", UriKind.Relative));

        act.Should().Throw<ArgumentException>();
    }
}
