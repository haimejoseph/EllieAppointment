using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Branding;

/// <summary>One client's data access: the query filter and row-level security show only the current client's theme.</summary>
internal sealed class ThemeStore(IDbContextFactory<AppDbContext> dbContextFactory) : IThemeStore
{
    public async Task<ClientTheme?> LoadAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (context.ClientId is not { } clientId)
        {
            return null;
        }

        return await context.ClientThemes.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? ClientTheme.Default(clientId);
    }

    public async Task<string?> FindImageKeyAsync(BrandingImage image, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var theme = await context.ClientThemes.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return theme?.ImageKey(image);
    }
}
