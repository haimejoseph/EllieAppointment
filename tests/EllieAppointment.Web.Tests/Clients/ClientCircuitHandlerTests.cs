using System.Security.Claims;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace EllieAppointment.Web.Tests.Clients;

public sealed class ClientCircuitHandlerTests
{
    private static readonly Guid _bella = Guid.CreateVersion7();
    private static readonly Guid _dental = Guid.CreateVersion7();

    private readonly FakeHostLookup _lookup = new() { ["bella.localhost"] = _bella };

    [Fact]
    public async Task A_circuit_on_a_client_hostname_gets_that_client()
    {
        var clientContext = await OpenCircuitAsync("http://bella.localhost:5000/", SignedIn.Anonymous);

        clientContext.HostKind.Should().Be(HostKind.Client);
        clientContext.ClientId.Should().Be(_bella);
    }

    [Fact]
    public async Task A_circuit_on_the_admin_address_gets_the_signed_in_users_client()
    {
        var clientContext = await OpenCircuitAsync("http://admin.localhost:5000/", SignedIn.UserOf(_dental));

        clientContext.HostKind.Should().Be(HostKind.Admin);
        clientContext.ClientId.Should().Be(_dental);
    }

    [Fact]
    public async Task A_circuit_on_an_unknown_host_has_no_client()
    {
        var clientContext = await OpenCircuitAsync("http://evil.example.com/", SignedIn.UserOf(_dental));

        clientContext.HostKind.Should().Be(HostKind.Unknown);
        clientContext.ClientId.Should().BeNull();
    }

    private async Task<ClientContext> OpenCircuitAsync(string baseUri, ClaimsPrincipal user)
    {
        var clientContext = new ClientContext();
        var handler = new ClientCircuitHandler(clientContext, _lookup.Resolver(), new TestNavigationManager(baseUri), new FixedAuthenticationState(user));

        // The handler does not use the circuit, which tests cannot construct.
        await handler.OnCircuitOpenedAsync(null!, TestContext.Current.CancellationToken);

        return clientContext;
    }

    private sealed class TestNavigationManager : NavigationManager
    {
        public TestNavigationManager(string baseUri) => Initialize(baseUri, baseUri);
    }

    private sealed class FixedAuthenticationState(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }
}
