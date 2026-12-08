using System.Globalization;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Validation;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branding;

namespace EllieAppointment.Application.SuperAdmin;

/// <param name="Design">One of the three designs.</param>
/// <param name="PrimaryColor">The brand color, such as <c>#0f766e</c>.</param>
/// <param name="BackgroundColor">The page color.</param>
/// <param name="TextColor">The text color.</param>
/// <param name="Texts">The site's own wording; empty parts fall back to defaults.</param>
/// <param name="Contact">The business's main contact details.</param>
public sealed record BrandingInput(SiteDesign Design, string? PrimaryColor, string? BackgroundColor, string? TextColor, ThemeTexts Texts, ThemeContact Contact);

/// <summary>A checked, resized picture, not yet stored.</summary>
public sealed record PreparedImage(byte[] Content, DetectedFileType Type);

/// <summary>What happens to one picture when the design is saved.</summary>
/// <param name="Replacement">The new picture, or null to remove the current one.</param>
public sealed record ImageChange(PreparedImage? Replacement)
{
    public static ImageChange Remove { get; } = new((PreparedImage?)null);
}

/// <param name="Colors">Readable colors.</param>
/// <param name="Texts">Within the limits.</param>
/// <param name="Contact">Within the limits, with a plain email address and https links.</param>
public sealed record ValidBranding(ThemeColors Colors, ThemeTexts Texts, ThemeContact Contact);

/// <param name="ClientId">The client.</param>
/// <param name="ClientName">The business name.</param>
/// <param name="Theme">The saved theme, or the default.</param>
public sealed record BrandingDetails(Guid ClientId, string ClientName, ClientTheme Theme);

/// <summary>
/// The super-admin's editor for a client's site: design, colors, text, contact details, and pictures. Clients never
/// change their own design. Pictures are checked by their content, resized, and stored under
/// <c>{clientId}/branding/</c> only when the design is saved; the files they replace are deleted after the save.
/// </summary>
public sealed class BrandingHandler(IClientAdministrationStore store, IFileStorage files, IImageProcessor images, IAuditLog audit, TimeProvider timeProvider)
{
    public const int MaxImageBytes = 8 * 1024 * 1024;
    public const string Folder = "branding";

    private static readonly DetectedFileType[] _allowedTypes = [FileTypes.Jpeg, FileTypes.Png, FileTypes.WebP];

    public async Task<BrandingDetails?> LoadAsync(Guid clientId, CancellationToken cancellationToken) =>
        await store.GetThemeAsync(clientId, cancellationToken) is { } found ? new BrandingDetails(clientId, found.ClientName, found.Theme) : null;

    public static string ImageRule(BrandingImage image) =>
        $"The {Describe(image)} must be a JPG, PNG, or WebP image of at most {MaxImageBytes / 1024 / 1024} MB.";

    /// <summary>
    /// Checks the upload by its content and shrinks it to fit: the logo as a PNG (it may be transparent), photos as
    /// JPEGs. Nothing is stored yet.
    /// </summary>
    public Result<PreparedImage> PrepareImage(BrandingImage image, UploadedFile upload)
    {
        var isAllowedType = upload.Content.Length is > 0 and <= MaxImageBytes && FileTypes.Detect(upload.Content) is { } type && _allowedTypes.Contains(type);
        var (maxWidth, maxHeight, format) = image switch
        {
            BrandingImage.Logo => (800, 300, ImageFormat.Png),
            BrandingImage.Hero => (2400, 1600, ImageFormat.Jpeg),
            _ => (1600, 1600, ImageFormat.Jpeg),
        };

        if (!isAllowedType || images.FitWithin(upload.Content, maxWidth, maxHeight, format) is not { } resized)
        {
            return Result.Failure<PreparedImage>(ImageRule(image));
        }

        return Result.Of(new PreparedImage(resized, format == ImageFormat.Png ? FileTypes.Png : FileTypes.Jpeg));
    }

    /// <summary>The checks <see cref="SaveAsync"/> makes, also for showing problems while the super-admin edits.</summary>
    public static Result<ValidBranding> Validate(BrandingInput input)
    {
        if (!ClientTheme.IsValidDesign(input.Design))
        {
            return Result.Failure<ValidBranding>("Choose one of the three designs.");
        }

        if (!HexColor.TryParse(input.PrimaryColor, out var primary) || !HexColor.TryParse(input.BackgroundColor, out var background) || !HexColor.TryParse(input.TextColor, out var text))
        {
            return Result.Failure<ValidBranding>("Each color is a hex code such as #0f766e.");
        }

        var colors = new ThemeColors(primary, background, text);
        if (colors.FindReadabilityProblem() is { } problem)
        {
            return Result.Failure<ValidBranding>(problem);
        }

        if (TextProblem(input.Texts) is { } textProblem)
        {
            return Result.Failure<ValidBranding>(textProblem);
        }

        var contact = input.Contact;
        if (contact.Phone?.Trim().Length > ThemeContact.MaxPhoneLength)
        {
            return Result.Failure<ValidBranding>($"The phone number is at most {ThemeContact.MaxPhoneLength} characters.");
        }

        string? email = null;
        if (!string.IsNullOrWhiteSpace(contact.Email) && !EmailAddresses.TryNormalize(contact.Email, out email))
        {
            return Result.Failure<ValidBranding>("Enter the business email as one address, or leave it empty.");
        }

        var links = contact.Cleaned();
        if (!ThemeContact.IsValidUrl(links.FacebookUrl) || !ThemeContact.IsValidUrl(links.InstagramUrl))
        {
            return Result.Failure<ValidBranding>("Social links must be full https:// addresses, such as https://facebook.com/yourpage.");
        }

        return Result.Of(new ValidBranding(colors, input.Texts, contact with { Email = email }));
    }

    /// <param name="clientId">The client.</param>
    /// <param name="input">The design, colors, text, and contact details.</param>
    /// <param name="imageChanges">The pictures to replace or remove; the others stay.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public async Task<Result> SaveAsync(Guid clientId, BrandingInput input, IReadOnlyDictionary<BrandingImage, ImageChange> imageChanges, CancellationToken cancellationToken)
    {
        var validated = Validate(input);
        if (!validated.Succeeded)
        {
            return validated;
        }

        var stored = new Dictionary<BrandingImage, string>();
        foreach (var (image, change) in imageChanges)
        {
            if (change.Replacement is { } replacement)
            {
                using var content = new MemoryStream(replacement.Content, writable: false);
                stored[image] = await files.SaveAsync(clientId, Folder, replacement.Type.Extension, content, cancellationToken);
            }
        }

        var replaced = new List<string>();
        var valid = validated.Value!;
        var result = await store.UpdateThemeAsync(clientId, theme =>
        {
            theme.ChangeDesign(input.Design);
            theme.SetColors(valid.Colors);
            theme.SetTexts(valid.Texts);
            theme.SetContact(valid.Contact);
            foreach (var image in imageChanges.Keys)
            {
                if (theme.SetImage(image, stored.GetValueOrDefault(image)) is { } old)
                {
                    replaced.Add(old);
                }
            }

            theme.MarkUpdated(timeProvider.GetUtcNow());
            return Result.Success;
        }, cancellationToken);

        foreach (var key in result.Succeeded ? replaced : stored.Values.ToList())
        {
            await files.DeleteAsync(key, cancellationToken);
        }

        if (result.Succeeded)
        {
            await audit.RecordAsync(clientId, AuditActions.ClientDesignChanged, Summary(input.Design, valid.Colors, imageChanges), clientId, cancellationToken);
        }

        return result;
    }

    private static string Summary(SiteDesign design, ThemeColors colors, IReadOnlyDictionary<BrandingImage, ImageChange> imageChanges)
    {
        var pictures = imageChanges
            .OrderBy(change => change.Key)
            .Select(change => change.Value.Replacement is null ? $"removed the {Describe(change.Key)}" : $"new {Describe(change.Key)}");
        var colorText = string.Create(CultureInfo.InvariantCulture, $"colors {colors.Primary}, {colors.Background}, {colors.Text}");
        return $"Saved the site design: {design}, {string.Join(", ", [colorText, .. pictures])}.";
    }

    private static string? TextProblem(ThemeTexts texts) =>
        texts.HeroHeading?.Trim().Length > ThemeTexts.MaxHeadingLength ? $"The hero heading is at most {ThemeTexts.MaxHeadingLength} characters."
        : texts.HeroText?.Trim().Length > ThemeTexts.MaxHeroTextLength ? $"The hero text is at most {ThemeTexts.MaxHeroTextLength} characters."
        : texts.AboutHeading?.Trim().Length > ThemeTexts.MaxHeadingLength ? $"The about heading is at most {ThemeTexts.MaxHeadingLength} characters."
        : texts.AboutText?.Trim().Length > ThemeTexts.MaxAboutTextLength ? $"The about text is at most {ThemeTexts.MaxAboutTextLength} characters."
        : null;

    private static string Describe(BrandingImage image) => image switch
    {
        BrandingImage.Logo => "logo",
        BrandingImage.Hero => "hero picture",
        _ => "about picture",
    };
}
