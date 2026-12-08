using System.Net;
using System.Text;
using System.Text.Json;
using EllieAppointment.Application.Email;
using EllieAppointment.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Infrastructure.Tests.Email;

public sealed class ResendEmailSenderTests
{
    private static readonly EmailMessage _message =
        new EmailContent().Paragraph("Hello").ToMessage("ana@example.com", "Welcome", replyTo: "owner@example.com");

    [Fact]
    public async Task Posts_the_email_to_resend_and_returns_its_id()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"id":"49a3999c-0ce1-4ea6-ab68-afcd6dc2e794"}""");

        var result = await CreateSender(handler).SendAsync(_message, TestContext.Current.CancellationToken);

        result.Should().Be(EmailSendResult.Sent("49a3999c-0ce1-4ea6-ab68-afcd6dc2e794"));
        handler.Request!.Method.Should().Be(HttpMethod.Post);
        handler.Request.RequestUri.Should().Be(new Uri("https://api.resend.com/emails"));
        handler.Request.Headers.Authorization!.ToString().Should().Be("Bearer re_test_key");

        using var body = JsonDocument.Parse(handler.Body!);
        var root = body.RootElement;
        root.GetProperty("from").GetString().Should().Be("EllieAppointment <no-reply@example.com>");
        root.GetProperty("to").EnumerateArray().Select(to => to.GetString()).Should().Equal("ana@example.com");
        root.GetProperty("subject").GetString().Should().Be("Welcome");
        root.GetProperty("text").GetString().Should().Be(_message.TextBody);
        root.GetProperty("html").GetString().Should().Be(_message.HtmlBody);
        root.GetProperty("reply_to").GetString().Should().Be("owner@example.com");
    }

    [Fact]
    public async Task Leaves_out_reply_to_when_there_is_none()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"id":"1"}""");
        var message = new EmailContent().Paragraph("Hello").ToMessage("ana@example.com", "Welcome");

        await CreateSender(handler).SendAsync(message, TestContext.Current.CancellationToken);

        using var body = JsonDocument.Parse(handler.Body!);
        body.RootElement.TryGetProperty("reply_to", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Sends_the_idempotency_key_and_the_sender_name_with_the_product_address()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"id":"1"}""");
        var message = new EmailContent().Paragraph("Hello").ToMessage("ana@example.com", "Welcome", senderName: "Bella Salon") with { IdempotencyKey = "0193a1b2-key" };

        await CreateSender(handler).SendAsync(message, TestContext.Current.CancellationToken);

        handler.Request!.Headers.GetValues("Idempotency-Key").Should().Equal("0193a1b2-key");
        using var body = JsonDocument.Parse(handler.Body!);
        body.RootElement.GetProperty("from").GetString().Should().Be("\"Bella Salon\" <no-reply@example.com>");
    }

    [Fact]
    public async Task Sends_no_idempotency_key_when_the_message_has_none()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"id":"1"}""");

        await CreateSender(handler).SendAsync(_message, TestContext.Current.CancellationToken);

        handler.Request!.Headers.Contains("Idempotency-Key").Should().BeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.UnprocessableEntity, false)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    public async Task A_refusal_is_returned_and_marked_transient_when_a_retry_may_work(HttpStatusCode statusCode, bool isTransient)
    {
        var handler = new RecordingHandler(statusCode, """{"statusCode":422,"name":"validation_error","message":"Invalid `to`: ana@example.com"}""");

        var result = await CreateSender(handler).SendAsync(_message, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeFalse();
        result.IsTransient.Should().Be(isTransient);
        result.Error.Should().Contain(((int)statusCode).ToString()).And.Contain("validation_error");
        result.Error.Should().NotContain("ana@example.com", "error text may be logged, and recipients are personal data");
    }

    [Fact]
    public async Task A_refusal_without_a_json_body_is_still_reported()
    {
        var handler = new RecordingHandler(HttpStatusCode.BadGateway, "<html>bad gateway</html>");

        var result = await CreateSender(handler).SendAsync(_message, TestContext.Current.CancellationToken);

        result.Should().Be(EmailSendResult.Failed("Resend answered 502 (no details).", isTransient: true));
    }

    [Fact]
    public async Task A_network_error_is_a_transient_failure()
    {
        var handler = new RecordingHandler(new HttpRequestException("connection refused"));

        var result = await CreateSender(handler).SendAsync(_message, TestContext.Current.CancellationToken);

        result.Should().Be(EmailSendResult.Failed("Resend could not be reached.", isTransient: true));
    }

    [Fact]
    public async Task A_cancelled_caller_is_not_reported_as_a_failed_email()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var handler = new RecordingHandler(HttpStatusCode.OK, "{}");

        var act = () => CreateSender(handler).SendAsync(_message, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private static ResendEmailSender CreateSender(RecordingHandler handler)
    {
        var options = new EmailOptions
        {
            From = "EllieAppointment <no-reply@example.com>",
            Resend = { ApiKey = "re_test_key" },
        };
        var httpClient = new HttpClient(handler) { BaseAddress = options.Resend.BaseAddress };
        httpClient.DefaultRequestHeaders.Authorization = new("Bearer", options.Resend.ApiKey);
        return new ResendEmailSender(httpClient, Options.Create(options), NullLogger<ResendEmailSender>.Instance);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _responseBody = "";
        private readonly Exception? _exception;

        public RecordingHandler(HttpStatusCode statusCode, string responseBody)
        {
            _statusCode = statusCode;
            _responseBody = responseBody;
        }

        public RecordingHandler(Exception exception) => _exception = exception;

        public HttpRequestMessage? Request { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);

            if (_exception is not null)
            {
                throw _exception;
            }

            return new HttpResponseMessage(_statusCode) { Content = new StringContent(_responseBody, Encoding.UTF8, "application/json") };
        }
    }
}
