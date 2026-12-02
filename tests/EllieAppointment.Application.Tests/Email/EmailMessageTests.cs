using EllieAppointment.Application.Email;

namespace EllieAppointment.Application.Tests.Email;

public sealed class EmailMessageTests
{
    [Fact]
    public void Addresses_are_trimmed()
    {
        var message = new EmailMessage(" ana@example.com ", " Subject ", "text", "<p>html</p>", " owner@example.com ");

        message.To.Should().Be("ana@example.com");
        message.ReplyTo.Should().Be("owner@example.com");
        message.Subject.Should().Be("Subject");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an address")]
    [InlineData("Ana <ana@example.com>")]
    [InlineData("ana@example.com, ben@example.com")]
    public void A_recipient_must_be_one_plain_address(string to)
    {
        var act = () => new EmailMessage(to, "Subject", "text", "html");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_subject_is_required()
    {
        var act = () => new EmailMessage("ana@example.com", " ", "text", "html");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_reply_to_must_be_an_address()
    {
        var act = () => new EmailMessage("ana@example.com", "Subject", "text", "html", replyTo: "nope");

        act.Should().Throw<ArgumentException>();
    }
}
