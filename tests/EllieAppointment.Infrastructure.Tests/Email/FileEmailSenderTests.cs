using EllieAppointment.Application.Email;
using EllieAppointment.Infrastructure.Email;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Infrastructure.Tests.Email;

public sealed class FileEmailSenderTests : IDisposable
{
    private readonly string _contentRoot = Path.Combine(Path.GetTempPath(), $"ellie-email-test-{Guid.NewGuid():N}");

    [Fact]
    public async Task Saves_the_email_as_an_html_file_under_the_content_root()
    {
        var message = new EmailContent()
            .Paragraph("Hello")
            .ToMessage("ana@example.com", "Welcome <b>", replyTo: "owner@example.com");
        var sender = new FileEmailSender(
            Options.Create(new EmailOptions { From = "Ellie <no-reply@example.com>", File = { Directory = "App_Data/emails" } }),
            new HostingEnvironment { EnvironmentName = Environments.Development, ContentRootPath = _contentRoot },
            TimeProvider.System,
            NullLogger<FileEmailSender>.Instance);

        var result = await sender.SendAsync(message, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        var file = Directory.GetFiles(Path.Combine(_contentRoot, "App_Data", "emails"), "*.html").Should().ContainSingle().Subject;
        var html = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        html.Should().Contain("ana@example.com").And.Contain("owner@example.com").And.Contain("Ellie &lt;no-reply@example.com&gt;")
            .And.Contain("Welcome &lt;b&gt;").And.Contain(message.HtmlBody);
    }

    public void Dispose()
    {
        if (Directory.Exists(_contentRoot))
        {
            Directory.Delete(_contentRoot, recursive: true);
        }
    }
}
