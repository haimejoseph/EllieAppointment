using EllieAppointment.Api;
using EllieAppointment.Application.Hosting;
using Microsoft.AspNetCore.Diagnostics;

namespace EllieAppointment.Web.Clients;

/// <summary>
/// Sets the request's <see cref="ClientContext"/> from its host and answers 404 for hosts that are not ours.
/// <c>/health</c> works on any host, because uptime monitors and load balancers may call it by IP address.
/// Must run after authentication, so the admin address can read the signed-in user's client.
/// </summary>
public sealed class ClientResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ClientContext clientContext, ClientHostResolver resolver)
    {
        if (!clientContext.IsInitialized)
        {
            var host = await resolver.ResolveAsync(context.Request.Host.Host, context.RequestAborted);
            clientContext.Initialize(host, context.User);
        }

        var isUnknownHost = clientContext.HostKind == HostKind.Unknown;
        var isHealthCheck = context.Request.Path.StartsWithSegments(EllieApi.HealthPath);

        // The status code pages middleware re-runs the pipeline to render the 404 page; let that run through.
        var isRenderingErrorPage = context.Features.Get<IStatusCodeReExecuteFeature>() is not null;

        if (isUnknownHost && !isHealthCheck && !isRenderingErrorPage)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context);
    }
}
