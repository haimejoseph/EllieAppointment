using System.Globalization;
using System.Security.Cryptography;
using EllieAppointment.Application.Site;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Branding;
using Microsoft.Extensions.Caching.Memory;

namespace EllieAppointment.Web.Branding;

/// <summary>A picture in a draft: the saved one, or a new upload that is not stored yet.</summary>
public sealed record DraftPicture(string? StoredKey, PreparedImage? Upload);

/// <summary>The super-admin's unsaved design for one client, as the preview shows it.</summary>
/// <param name="Design">The design.</param>
/// <param name="Colors">The last colors that could be read; unreadable ones are previewed too, so the problem shows.</param>
/// <param name="Texts">The site's text.</param>
/// <param name="Contact">The contact details.</param>
/// <param name="Pictures">The pictures the site would have.</param>
/// <param name="Revision">Changes with every edit, so the preview's addresses change and the browser reloads them.</param>
public sealed record BrandingDraft(
    SiteDesign Design,
    ThemeColors Colors,
    ThemeTexts Texts,
    ThemeContact Contact,
    IReadOnlyDictionary<BrandingImage, DraftPicture> Pictures,
    int Revision)
{
    public SiteLook ToLook() =>
        new(Design, ThemePalette.From(Colors), Texts, Contact, Pictures.Keys.ToHashSet(), Revision.ToString(CultureInfo.InvariantCulture));
}

/// <summary>
/// Unsaved designs, kept in this server's memory for the preview (half an hour after the last edit) and never shown
/// on the live site. A preview is found by its client and a random token, so one client's draft can never answer for
/// another client, and an address cannot be guessed.
/// </summary>
public sealed class BrandingPreviews(IMemoryCache cache)
{
    private static readonly TimeSpan _keepFor = TimeSpan.FromMinutes(30);

    /// <returns>The new preview's token.</returns>
    public string Start(Guid clientId, BrandingDraft draft)
    {
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        Update(clientId, token, draft);
        return token;
    }

    public void Update(Guid clientId, string token, BrandingDraft draft) =>
        cache.Set(Key(clientId, token), draft, new MemoryCacheEntryOptions { SlidingExpiration = _keepFor });

    public BrandingDraft? Find(Guid clientId, string token) =>
        cache.TryGetValue(Key(clientId, token), out BrandingDraft? draft) ? draft : null;

    public void End(Guid clientId, string token) => cache.Remove(Key(clientId, token));

    private static string Key(Guid clientId, string token) => $"branding-preview:{clientId:N}:{token}";
}
