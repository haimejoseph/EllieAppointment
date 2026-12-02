using System.Security.Claims;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.Http;

namespace EllieAppointment.Web.Tests.Clients;

public sealed class ClientResolutionMiddlewareTests
{
    private static readonly Guid _bella = Guid.CreateVersion7();
    private static readonly Guid _dental = Guid.CreateVersion7();

    private readonly FakeHostLookup _lookup = new() { ["bella.localhost"] = _bella };

    [Fact]
    public async Task A_client_hostname_sets_that_client()
    {
        var (clientContext, _, nextCalled) = await RunAsync("bella.localhost", "/", SignedIn.Anonymous);

        clientContext.HostKind.Should().Be(HostKind.Client);
        clientContext.ClientId.Should().Be(_bella);
        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task On_a_client_hostname_the_host_wins_over_the_signed_in_users_client()
    {
        var (clientContext, _, _) = await RunAsync("bella.localhost", "/", SignedIn.UserOf(_dental));

        clientContext.ClientId.Should().Be(_bella);
    }

    [Fact]
    public async Task On_the_admin_address_the_client_comes_from_the_signed_in_user()
    {
        var (clientContext, _, nextCalled) = await RunAsync("admin.localhost", "/admin", SignedIn.UserOf(_dental));

        clientContext.HostKind.Should().Be(HostKind.Admin);
        clientContext.ClientId.Should().Be(_dental);
        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task On_the_admin_address_nobody_signed_in_means_no_client()
    {
        var (clientContext, _, _) = await RunAsync("admin.localhost", "/admin", SignedIn.Anonymous);

        clientContext.ClientId.Should().BeNull();
    }

    [Fact]
    public async Task A_client_claim_is_ignored_when_the_user_is_not_authenticated()
    {
        var unauthenticated = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClientClaims.ClientId, _dental.ToString())]));

        var (clientContext, _, _) = await RunAsync("admin.localhost", "/admin", unauthenticated);

        clientContext.ClientId.Should().BeNull();
    }

    [Fact]
    public async Task The_root_domain_has_no_client()
    {
        var (clientContext, _, nextCalled) = await RunAsync("localhost", "/", SignedIn.UserOf(_dental));

        clientContext.HostKind.Should().Be(HostKind.Platform);
        clientContext.ClientId.Should().BeNull();
        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task An_unknown_host_is_answered_with_404()
    {
        var (clientContext, statusCode, nextCalled) = await RunAsync("evil.example.com", "/", SignedIn.Anonymous);

        clientContext.ClientId.Should().BeNull();
        statusCode.Should().Be(StatusCodes.Status404NotFound);
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task Health_passes_through_on_an_unknown_host()
    {
        var (_, _, nextCalled) = await RunAsync("10.0.0.5", "/health", SignedIn.Anonymous);

        nextCalled.Should().BeTrue();
    }

    private async Task<(ClientContext ClientContext, int StatusCode, bool NextCalled)> RunAsync(string host, string path, ClaimsPrincipal user)
    {
        var nextCalled = false;
        var middleware = new ClientResolutionMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var httpContext = new DefaultHttpContext { User = user };
        httpContext.Request.Host = new HostString(host, 5000);
        httpContext.Request.Path = path;
        var clientContext = new ClientContext();

        await middleware.InvokeAsync(httpContext, clientContext, _lookup.Resolver());

        return (clientContext, httpContext.Response.StatusCode, nextCalled);
    }
}
