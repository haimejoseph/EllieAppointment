namespace EllieAppointment.Domain.Branding;

/// <summary>The pictures of a client's site, each stored once under <c>{clientId}/branding/</c>.</summary>
public enum BrandingImage
{
    Logo,
    Hero,
    About,
}

/// <param name="HeroHeading">The big heading; the business name when empty.</param>
/// <param name="HeroText">The line under it.</param>
/// <param name="AboutHeading">The about section's heading.</param>
/// <param name="AboutText">The about section's text; line breaks are kept.</param>
public sealed record ThemeTexts(string? HeroHeading, string? HeroText, string? AboutHeading, string? AboutText)
{
    public const int MaxHeadingLength = 120;
    public const int MaxHeroTextLength = 300;
    public const int MaxAboutTextLength = 2000;

    public static ThemeTexts None { get; } = new(null, null, null, null);

    /// <summary>Trimmed, with empty parts as null (the site's default wording).</summary>
    public ThemeTexts Cleaned() => new(Clean(HeroHeading), Clean(HeroText), Clean(AboutHeading), Clean(AboutText));

    internal static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <param name="Phone">The business's main number.</param>
/// <param name="Email">The business's main address.</param>
/// <param name="FacebookUrl">An <c>https</c> link.</param>
/// <param name="InstagramUrl">An <c>https</c> link.</param>
public sealed record ThemeContact(string? Phone, string? Email, string? FacebookUrl, string? InstagramUrl)
{
    public const int MaxPhoneLength = 40;
    public const int MaxEmailLength = 254;
    public const int MaxUrlLength = 300;

    public static ThemeContact None { get; } = new(null, null, null, null);

    /// <summary>Trimmed, with empty parts as null.</summary>
    public ThemeContact Cleaned() =>
        new(ThemeTexts.Clean(Phone), ThemeTexts.Clean(Email), ThemeTexts.Clean(FacebookUrl), ThemeTexts.Clean(InstagramUrl));

    /// <summary>Only absolute <c>https</c> links, so a link can never run script or point at a local file.</summary>
    public static bool IsValidUrl(string? url) =>
        url is null
        || (url.Length <= MaxUrlLength && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(uri.Host));
}

/// <summary>
/// How a client's public site looks: one of the three designs, the brand colors, the site's text, contact details,
/// and pictures. Only the super-admin changes it. A client without a saved theme shows <see cref="Default"/>.
/// <see cref="UpdatedUtc"/> versions the theme's stylesheet and picture addresses, so browsers fetch new ones after
/// each save.
/// </summary>
public sealed class ClientTheme : ClientOwnedEntity
{
    public ClientTheme(SiteDesign design, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        Design = design;
        Colors = ThemeColors.DefaultsFor(design);
        UpdatedUtc = createdUtc.ToUniversalTime();
    }

    private ClientTheme()
    {
    }

    public Guid Id { get; private set; }

    public SiteDesign Design { get; private set; }

    public ThemeColors Colors
    {
        get => new(PrimaryColor, BackgroundColor, TextColor);
        private set => (PrimaryColor, BackgroundColor, TextColor) = (value.Primary, value.Background, value.Text);
    }

    public HexColor PrimaryColor { get; private set; }

    public HexColor BackgroundColor { get; private set; }

    public HexColor TextColor { get; private set; }

    public string? HeroHeading { get; private set; }

    public string? HeroText { get; private set; }

    public string? AboutHeading { get; private set; }

    public string? AboutText { get; private set; }

    public string? ContactPhone { get; private set; }

    public string? ContactEmail { get; private set; }

    public string? FacebookUrl { get; private set; }

    public string? InstagramUrl { get; private set; }

    public string? LogoKey { get; private set; }

    public string? HeroImageKey { get; private set; }

    public string? AboutImageKey { get; private set; }

    public DateTimeOffset UpdatedUtc { get; private set; }

    public ThemeTexts Texts => new(HeroHeading, HeroText, AboutHeading, AboutText);

    public ThemeContact Contact => new(ContactPhone, ContactEmail, FacebookUrl, InstagramUrl);

    /// <summary>What a client's site looks like before the super-admin saves anything; never stored.</summary>
    public static ClientTheme Default(Guid clientId)
    {
        var theme = new ClientTheme(SiteDesign.Fresh, DateTimeOffset.UnixEpoch);
        theme.AssignToClient(clientId);
        return theme;
    }

    public static bool IsValidDesign(SiteDesign design) => Enum.IsDefined(design);

    public static bool IsValidTexts(ThemeTexts texts) =>
        Fits(texts.HeroHeading, ThemeTexts.MaxHeadingLength)
        && Fits(texts.HeroText, ThemeTexts.MaxHeroTextLength)
        && Fits(texts.AboutHeading, ThemeTexts.MaxHeadingLength)
        && Fits(texts.AboutText, ThemeTexts.MaxAboutTextLength);

    /// <summary>Checks lengths and link schemes; the email address's form is checked by the caller.</summary>
    public static bool IsValidContact(ThemeContact contact) =>
        Fits(contact.Phone, ThemeContact.MaxPhoneLength)
        && Fits(contact.Email, ThemeContact.MaxEmailLength)
        && ThemeContact.IsValidUrl(ThemeTexts.Clean(contact.FacebookUrl))
        && ThemeContact.IsValidUrl(ThemeTexts.Clean(contact.InstagramUrl));

    /// <summary>Switching the design keeps the colors, text, and pictures.</summary>
    public void ChangeDesign(SiteDesign design)
    {
        if (!IsValidDesign(design))
        {
            throw new ArgumentOutOfRangeException(nameof(design), design, "Not one of the three designs.");
        }

        Design = design;
    }

    public void SetColors(ThemeColors colors)
    {
        if (colors.FindReadabilityProblem() is { } problem)
        {
            throw new ArgumentException(problem, nameof(colors));
        }

        Colors = colors;
    }

    /// <summary>Empty text is stored as null, so the site shows its default wording.</summary>
    public void SetTexts(ThemeTexts texts)
    {
        if (!IsValidTexts(texts))
        {
            throw new ArgumentException("A site text is too long.", nameof(texts));
        }

        (HeroHeading, HeroText, AboutHeading, AboutText) = texts.Cleaned();
    }

    public void SetContact(ThemeContact contact)
    {
        if (!IsValidContact(contact))
        {
            throw new ArgumentException("A contact detail is too long, or a link is not an https address.", nameof(contact));
        }

        (ContactPhone, ContactEmail, FacebookUrl, InstagramUrl) = contact.Cleaned();
    }

    public string? ImageKey(BrandingImage image) => image switch
    {
        BrandingImage.Logo => LogoKey,
        BrandingImage.Hero => HeroImageKey,
        BrandingImage.About => AboutImageKey,
        _ => throw new ArgumentOutOfRangeException(nameof(image), image, null),
    };

    /// <param name="image">Which picture.</param>
    /// <param name="key">The stored file, or null to remove the picture.</param>
    /// <returns>The file it replaces, for the caller to delete once the change is saved.</returns>
    public string? SetImage(BrandingImage image, string? key)
    {
        var previous = ImageKey(image);
        switch (image)
        {
            case BrandingImage.Logo:
                LogoKey = key;
                break;
            case BrandingImage.Hero:
                HeroImageKey = key;
                break;
            case BrandingImage.About:
                AboutImageKey = key;
                break;
        }

        return previous == key ? null : previous;
    }

    public void MarkUpdated(DateTimeOffset now) => UpdatedUtc = now.ToUniversalTime();

    private static bool Fits(string? text, int maxLength) => text is null || text.Trim().Length <= maxLength;
}
