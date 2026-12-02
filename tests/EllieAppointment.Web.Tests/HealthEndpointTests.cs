using System.Net;
using EllieAppointment.Api;

namespace EllieAppointment.Web.Tests;

public sealed class HealthEndpointTests(WebAppFactory app)
{
    [Fact]
    public async Task Health_is_healthy_when_the_database_is_reachable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = app.CreateClient();

        var response = await client.GetAsync(EllieApi.HealthPath, cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(cancellationToken)).Should().Be("Healthy");
    }

    [Fact]
    public async Task Health_is_unhealthy_when_the_database_is_unreachable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var appWithoutDatabase = app.WithConfiguration(
            WebAppFactory.AppConnectionStringKey,
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=3");
        using var client = appWithoutDatabase.CreateClient();

        var response = await client.GetAsync(EllieApi.HealthPath, cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }
}
