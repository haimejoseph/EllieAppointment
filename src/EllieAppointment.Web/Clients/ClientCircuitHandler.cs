using EllieAppointment.Application.Hosting;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace EllieAppointment.Web.Clients;

/// <summary>
/// An interactive circuit is its own DI scope, without the request that rendered the page, so its
/// <see cref="ClientContext"/> is set here when the circuit opens, before its components render.
/// The host comes from the page address the browser reports; that is no more trusted than a request's Host
/// header, which also only chooses which public site to show. On the admin address the client comes from the
/// signed-in user, never from the address.
/// </summary>
public sealed class ClientCircuitHandler(
    ClientContext clientContext,
    ClientHostResolver resolver,
    NavigationManager navigation,
    AuthenticationStateProvider authenticationStateProvider) : CircuitHandler
{
    public override async Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (clientContext.IsInitialized)
        {
            return;
        }

        var host = await resolver.ResolveAsync(new Uri(navigation.BaseUri).Host, cancellationToken);
        // Read once on purpose: a user belongs to one business, so their client cannot change during a circuit,
        // and signing out or losing access ends the circuit (Phase 2) rather than switching it to another client.
#pragma warning disable BL0013
        var authenticationState = await authenticationStateProvider.GetAuthenticationStateAsync();
#pragma warning restore BL0013
        clientContext.Initialize(host, authenticationState.User);
    }

    /// <summary>Each event from the browser (a click, a form, a timer's render) logs with the circuit's client.</summary>
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            using (ClientLogging.Push(clientContext.ClientId))
            {
                await next(context);
            }
        };
}
