using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Domain.Tests.Appointments;

public sealed class CustomerAndInquiryTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("09171234567")]
    [InlineData("+63 917 123 4567")]
    [InlineData("(02) 8123-4567")]
    [InlineData("0917.123.4567")]
    public void Common_mobile_number_formats_are_accepted(string mobile) =>
        Customer.IsValidMobile(mobile).Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("123456")]
    [InlineData("1234567890123456")]
    [InlineData("0917-CALL-ME")]
    [InlineData("++63 917 123 4567")]
    [InlineData("<script>")]
    public void Other_mobile_numbers_are_refused(string mobile) =>
        Customer.IsValidMobile(mobile).Should().BeFalse();

    [Fact]
    public void A_customer_is_found_by_their_email_whatever_its_letter_case()
    {
        var customer = new Customer(" Juan ", " Juan@Example.COM ", " 0917 123 4567 ", _now);

        customer.Name.Should().Be("Juan");
        customer.Email.Should().Be("Juan@Example.COM");
        customer.NormalizedEmail.Should().Be("juan@example.com");
        customer.Mobile.Should().Be("0917 123 4567");
    }

    [Fact]
    public void An_appointment_request_keeps_what_was_asked_for()
    {
        var branchId = Guid.CreateVersion7();
        var serviceId = Guid.CreateVersion7();
        var start = _now.AddDays(1);

        var inquiry = Inquiry.ForAppointmentRequest(branchId, serviceId, staffId: null, start, new ContactDetails("Juan", "juan@example.com", "09171234567", " "), _now);

        inquiry.Kind.Should().Be(InquiryKind.AppointmentRequest);
        inquiry.BranchId.Should().Be(branchId);
        inquiry.ServiceId.Should().Be(serviceId);
        inquiry.StaffId.Should().BeNull();
        inquiry.RequestedStartUtc.Should().Be(start);
        inquiry.Message.Should().BeNull();
        inquiry.Mobile.Should().Be("09171234567");
    }

    [Fact]
    public void A_contact_message_needs_a_name_and_a_message_and_a_valid_mobile_if_given()
    {
        var branchId = Guid.CreateVersion7();

        var message = Inquiry.ForMessage(branchId, "Ana", "ana@example.com", " ", " Are you open on Sundays? ", _now);
        var noMessage = () => Inquiry.ForMessage(branchId, "Ana", "ana@example.com", null, " ", _now);
        var badMobile = () => Inquiry.ForMessage(branchId, "Ana", "ana@example.com", "12", "Hello", _now);
        var tooLong = () => Inquiry.ForMessage(branchId, "Ana", "ana@example.com", null, new string('x', Inquiry.MaxMessageLength + 1), _now);

        message.Kind.Should().Be(InquiryKind.ContactMessage);
        message.Mobile.Should().BeNull();
        message.Message.Should().Be("Are you open on Sundays?");
        noMessage.Should().Throw<ArgumentException>();
        badMobile.Should().Throw<ArgumentException>();
        tooLong.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Codes_are_six_digits_and_tokens_are_long_and_url_safe()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => Secrets.NewCode()).ToList();
        var tokens = Enumerable.Range(0, 200).Select(_ => Secrets.NewToken()).ToList();

        codes.Should().AllSatisfy(code => code.Should().MatchRegex("^[0-9]{6}$"));
        codes.Distinct().Count().Should().BeGreaterThan(150, "codes are random");
        tokens.Should().OnlyHaveUniqueItems();
        tokens.Should().AllSatisfy(token => token.Should().MatchRegex("^[A-Za-z0-9_-]{43}$"));
    }
}
