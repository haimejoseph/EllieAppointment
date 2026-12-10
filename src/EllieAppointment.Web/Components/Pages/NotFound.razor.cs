using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Site;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Pages;

/// <summary>
/// "Not found" in the client's own design on its site, so a visitor with an old link can still find their way;
/// a plain card elsewhere. Missing pages are never indexed.
/// </summary>
public partial class NotFound
{
    [CascadingParameter]
    private HttpContext? HttpContext { get; set; }

    [Inject]
    private CurrentSite Site { get; set; } = default!;

    [Inject]
    private ClientContext ClientContext { get; set; } = default!;

    private SiteOverview? _site;
    private bool _isLoaded;

    protected override async Task OnInitializedAsync()
    {
        // On the admin address the signed-in user's client is known too, but its site is not the page being shown.
        if (ClientContext.HostKind == HostKind.Client)
        {
            _site = await Site.LoadAsync(HttpContext?.RequestAborted ?? CancellationToken.None);
        }

        _isLoaded = true;
    }
}
