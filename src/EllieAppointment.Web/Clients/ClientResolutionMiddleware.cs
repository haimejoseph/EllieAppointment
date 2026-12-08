using EllieAppointment.Api;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Web.Accounts;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Diagnostics;

namespace EllieAppointment.Web.Clients;

/// <summary>
/// Sets the request's <see cref="ClientContext"/> from its host and answers 404 for hosts that are not ours.
/// <c>/health</c> works on any host, because uptime monitors and load balancers may call it by IP address.
/// Admin and sign-in pages answer only on the admin address, whose root goes to the client admin area; the public
/// appointment pages answer only on a client's site.
/// A suspended or cancelled client's site answers every page with "temporarily unavailable".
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

        if (clientContext.HostKind == HostKind.Client && !clientContext.IsClientActive && !isHealthCheck)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(UnavailablePage.Html, context.RequestAborted);
            return;
        }

        var isAdminHost = clientContext.HostKind == HostKind.Admin;

        // Sign-in and admin pages exist only on the admin address, so a client's site never shows them.
        if (!isAdminHost && AdminAreas.IsAdminAddressPath(context.Request.Path) && !isRenderingErrorPage)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (clientContext.HostKind != HostKind.Client && SiteAreas.IsSitePath(context.Request.Path) && !isRenderingErrorPage)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (isAdminHost && context.Request.Path == "/")
        {
            context.Response.Redirect(AdminAreas.AdminHome);
            return;
        }

        await next(context);
    }
}
