using System.Globalization;
using EllieAppointment.Domain.Branding;

namespace EllieAppointment.Application.Site;

/// <summary>
/// The current client's theme, read-only, for the public site. The app role may only read themes; the super-admin
/// saves them through <see cref="SuperAdmin.IClientAdministrationStore"/>.
/// </summary>
public interface IThemeStore
{
    /// <returns>The saved theme, <see cref="ClientTheme.Default"/> when none was saved, or null without a current client.</returns>
    Task<ClientTheme?> LoadAsync(CancellationToken cancellationToken);

    /// <returns>The storage key of the current client's picture, or null when there is none.</returns>
    Task<string?> FindImageKeyAsync(BrandingImage image, CancellationToken cancellationToken);
}

/// <summary>How a client's site looks, ready to draw.</summary>
/// <param name="Design">One of the three designs.</param>
/// <param name="Palette">Every color, all readable.</param>
/// <param name="Texts">The site's own wording; null parts fall back to defaults.</param>
/// <param name="Contact">The business's main contact details.</param>
/// <param name="Images">The pictures the client has.</param>
/// <param name="Version">Changes with every save, so stylesheet and picture addresses change too.</param>
public sealed record SiteLook(SiteDesign Design, ThemePalette Palette, ThemeTexts Texts, ThemeContact Contact, IReadOnlySet<BrandingImage> Images, string Version)
{
    public bool Has(BrandingImage image) => Images.Contains(image);

    public static SiteLook From(ClientTheme theme) =>
        new(
            theme.Design,
            ThemePalette.From(theme.Colors),
            theme.Texts,
            theme.Contact,
            Enum.GetValues<BrandingImage>().Where(image => theme.ImageKey(image) is not null).ToHashSet(),
            theme.UpdatedUtc.UtcTicks.ToString(CultureInfo.InvariantCulture));
}
