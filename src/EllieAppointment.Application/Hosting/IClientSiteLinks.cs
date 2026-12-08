namespace EllieAppointment.Application.Hosting;

/// <summary>
/// The current client's public site address, for links in emails sent from the admin area, where the request's own
/// address is the admin address. It is the client's primary verified hostname, with the scheme and port of the
/// admin address.
/// </summary>
public interface IClientSiteLinks
{
    /// <returns>The site's root, ending in a slash, or null when the client has no verified primary hostname.</returns>
    Task<Uri?> SiteUrlAsync(CancellationToken cancellationToken);
}
