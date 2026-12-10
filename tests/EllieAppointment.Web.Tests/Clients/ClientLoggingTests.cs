using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace EllieAppointment.Web.Tests.Clients;

public sealed class ClientLoggingTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_request_on_a_clients_site_logs_with_that_client()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var lines = new CapturedLogs();
        using var host = WithCapturedLogs(lines);
        using var client = host.CreateClientFor(bella.Hostname);

        await client.GetAsync("/", _cancellationToken);

        var summary = RequestSummary(lines, "/");
        summary.Properties[ClientLogging.PropertyName].ToString().Should().Be(bella.Client.Id.ToString());
    }

    [Fact]
    public async Task A_request_without_a_client_logs_without_one()
    {
        var lines = new CapturedLogs();
        using var host = WithCapturedLogs(lines);
        using var client = host.CreateClientFor("admin.localhost");

        await client.GetAsync("/admin/login", _cancellationToken);

        RequestSummary(lines, "/admin/login").Properties.Should().NotContainKey(ClientLogging.PropertyName);
    }

    [Fact]
    public async Task Private_links_are_logged_without_their_token()
    {
        var bella = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        var lines = new CapturedLogs();
        using var host = WithCapturedLogs(lines);
        using var client = host.CreateClientFor(bella.Hostname);
        const string Token = "SECRET-TOKEN-1234567890";

        await client.GetAsync($"/my-appointment/{Token}/cancel?x={Token}", _cancellationToken);

        RequestSummary(lines, "/my-appointment/{hidden}/cancel").Should().NotBeNull();
        lines.Events.Should().NotContain(line => line.RenderMessage(null).Contains(Token)
            || line.Properties.Values.Any(value => value.ToString().Contains(Token)));
    }

    [Theory]
    [InlineData("/my-appointment/abc", "/my-appointment/{hidden}")]
    [InlineData("/my-appointment/abc/change", "/my-appointment/{hidden}/change")]
    [InlineData("/super/clients/0b9e/preview/tok/theme.css", "/super/clients/0b9e/preview/{hidden}/theme.css")]
    [InlineData("/admin/posts/0b9e/preview", "/admin/posts/0b9e/preview")]
    [InlineData("/appointment/main", "/appointment/main")]
    public void Secret_parts_of_paths_are_hidden(string path, string logged) =>
        RequestLogging.SafePath(path).Should().Be(logged);

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> WithCapturedLogs(CapturedLogs lines) =>
        app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILogEventSink>(lines)));

    private static LogEvent RequestSummary(CapturedLogs lines, string path) =>
        lines.Events.Single(line =>
            line.Properties.TryGetValue("SourceContext", out var source) && source.ToString().Contains("RequestLoggingMiddleware")
            && line.Properties.TryGetValue("RequestPath", out var value) && value is ScalarValue { Value: string logged } && logged == path);
}
