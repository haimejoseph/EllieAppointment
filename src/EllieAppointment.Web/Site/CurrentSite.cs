using EllieAppointment.Application.Site;

namespace EllieAppointment.Web.Site;

/// <summary>
/// The current client's site, loaded once per request and shared by the page and its frame. Scoped, so it never
/// outlives the request or reaches another client.
/// </summary>
public sealed class CurrentSite(SiteDirectory directory)
{
    private Task<SiteOverview?>? _overview;

    /// <returns>Null without a current client.</returns>
    public Task<SiteOverview?> LoadAsync(CancellationToken cancellationToken) => _overview ??= directory.LoadAsync(cancellationToken);
}
