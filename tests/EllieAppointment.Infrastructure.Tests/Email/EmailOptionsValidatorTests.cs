using EllieAppointment.Infrastructure.Email;

namespace EllieAppointment.Infrastructure.Tests.Email;

public sealed class EmailOptionsValidatorTests
{
    [Fact]
    public void Resend_needs_an_api_key()
    {
        var result = new EmailOptionsValidator().Validate(null, new EmailOptions { From = "no-reply@example.com" });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Email:Resend:ApiKey");
    }

    [Fact]
    public void The_file_provider_needs_no_api_key()
    {
        var result = new EmailOptionsValidator().Validate(null, new EmailOptions { Provider = EmailProvider.File, From = "no-reply@example.com" });

        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an address")]
    public void The_sender_must_be_an_address(string from)
    {
        var result = new EmailOptionsValidator().Validate(null, new EmailOptions { Provider = EmailProvider.File, From = from });

        result.FailureMessage.Should().Contain("Email:From");
    }

    [Fact]
    public void The_sender_may_have_a_display_name()
    {
        var result = new EmailOptionsValidator().Validate(
            null, new EmailOptions { From = "EllieAppointment <no-reply@example.com>", Resend = { ApiKey = "re_key" } });

        result.Succeeded.Should().BeTrue();
    }
}
