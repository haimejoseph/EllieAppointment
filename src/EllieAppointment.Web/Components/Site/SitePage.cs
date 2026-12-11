using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>A public page of a client's site, rendered statically for each request.</summary>
public abstract class SitePage : ComponentBase
{
    [CascadingParameter]
    protected HttpContext HttpContext { get; set; } = default!;

    [Inject]
    protected CurrentSite Site { get; set; } = default!;

    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;

    protected CancellationToken Aborted => HttpContext.RequestAborted;

    /// <summary>A path on this site as a full address, for canonical links and shared-link tags.</summary>
    protected string Absolute(string path) => Navigation.ToAbsoluteUri(path).AbsoluteUri;

    /// <summary>
    /// The steps are service, staff, time, details, and code, after a branch step when there is more than one branch.
    /// </summary>
    /// <param name="site">The current site.</param>
    /// <param name="step">The step's number without the branch step (service is 1).</param>
    protected static (int Step, int Steps) StepOf(SiteOverview site, int step) =>
        site.Branches.Count > 1 ? (step + 1, 6) : (step, 5);

    /// <summary>
    /// For pages with personal details or private links: browsers and proxies keep no copy, and the address is not
    /// sent to other sites.
    /// </summary>
    protected void KeepPrivate()
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
