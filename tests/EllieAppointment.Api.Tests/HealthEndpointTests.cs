using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EllieAppointment.Api.Tests;

public sealed class HealthEndpointTests
{
    [Fact]
    public async Task Health_returns_200_when_every_check_is_healthy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAppAsync(HealthCheckResult.Healthy(), cancellationToken);
        using var client = app.GetTestClient();

        var response = await client.GetAsync(EllieApi.HealthPath, cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(cancellationToken)).Should().Be("Healthy");
    }

    [Fact]
    public async Task Health_returns_503_without_details_when_a_check_is_unhealthy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAppAsync(HealthCheckResult.Unhealthy("database host db.internal is unreachable"), cancellationToken);
        using var client = app.GetTestClient();

        var response = await client.GetAsync(EllieApi.HealthPath, cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(cancellationToken)).Should().Be("Unhealthy");
    }

    private static async Task<WebApplication> StartAppAsync(HealthCheckResult result, CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddEllieApi();
        builder.Services.AddHealthChecks().AddCheck("stub", () => result);

        var app = builder.Build();
        app.MapEllieApi();
        await app.StartAsync(cancellationToken);
        return app;
    }
}
