using EllieAppointment.Application.Hosting;
using EllieAppointment.Web.Accounts;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using static Microsoft.AspNetCore.Components.Web.RenderMode;

namespace EllieAppointment.Web.Components;

public partial class App
{
    [Inject]
    private ClientContext ClientContext { get; set; } = default!;

    [CascadingParameter]
    private HttpContext HttpContext { get; set; } = default!;

    private string Nonce => CspNonce.For(HttpContext);

    private bool IsAdminAddress => ClientContext.HostKind == HostKind.Admin;

    private bool IsClientSite => ClientContext.HostKind == HostKind.Client;

    /// <summary>
    /// The admin areas run as Interactive Server; their sign-in pages opt out with
    /// <c>[ExcludeFromInteractiveRouting]</c>, because signing in sets a cookie, which needs a normal request.
    /// Every other page, including the public site, is static.
    /// </summary>
    private IComponentRenderMode? PageRenderMode =>
        IsAdminAddress && AdminAreas.IsInteractivePath(HttpContext.Request.Path) && HttpContext.AcceptsInteractiveRouting()
            ? InteractiveServer
            : null;
}
