using EllieAppointment.Application.Hosting;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace EllieAppointment.Infrastructure.Hosting;

/// <summary>
/// One client's data access: the app role may read its own client's hostnames. The scheme and port come from
/// <c>Hosting:AdminUrl</c> (<c>http://admin.localhost:5000</c> locally gives <c>http://demo1.localhost:5000/</c>);
/// without it, HTTPS on the default port.
/// </summary>
internal sealed class ClientSiteLinks(IDbContextFactory<AppDbContext> dbContextFactory, IConfiguration configuration) : IClientSiteLinks
{
    public async Task<Uri?> SiteUrlAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var hostname = await context.ClientDomains
            .Where(domain => domain.IsPrimary && domain.IsVerified)
            .Select(domain => domain.Hostname)
            .SingleOrDefaultAsync(cancellationToken);
        if (hostname is null)
        {
            return null;
        }

        var builder = Uri.TryCreate(configuration[AccountLinks.AdminUrlKey], UriKind.Absolute, out var adminUrl)
            ? new UriBuilder(adminUrl.Scheme, hostname, adminUrl.IsDefaultPort ? -1 : adminUrl.Port)
            : new UriBuilder(Uri.UriSchemeHttps, hostname);
        builder.Path = "/";
        return builder.Uri;
    }
}
