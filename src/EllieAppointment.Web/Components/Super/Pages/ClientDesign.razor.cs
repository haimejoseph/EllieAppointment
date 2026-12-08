using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Web.Branding;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super.Pages;

/// <summary>
/// The super-admin's design editor for one client. Every edit updates an unsaved draft that the preview frame shows;
/// only "Save and publish" changes the live site. New pictures are checked and resized when chosen, and stored when
/// saved.
/// </summary>
public sealed partial class ClientDesign : IDisposable
{
    [Inject]
    private BrandingHandler Handler { get; set; } = default!;

    [Inject]
    private BrandingPreviews Previews { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private readonly Dictionary<BrandingImage, DraftPicture> _pictures = [];
    private readonly HashSet<BrandingImage> _changedPictures = [];
    private readonly ColorField[] _colorFields;

    private BrandingDetails? _details;
    private bool _notFound;
    private bool _saving;
    private string? _error;
    private string? _colorProblem;
    private bool _phoneWidth;
    private string? _token;
    private string? _previewUrl;
    private int _revision;

    private SiteDesign _design;
    private string? _primary;
    private string? _background;
    private string? _text;
    private ThemeColors _lastReadableColors = ThemeColors.DefaultsFor(SiteDesign.Fresh);
    private string? _heroHeading;
    private string? _heroText;
    private string? _aboutHeading;
    private string? _aboutText;
    private string? _phone;
    private string? _email;
    private string? _facebookUrl;
    private string? _instagramUrl;

    public ClientDesign() =>
        _colorFields =
        [
            new("Main color", "Buttons, links, and highlights.", () => _primary, value => _primary = value),
            new("Background", "The page.", () => _background, value => _background = value),
            new("Text", "Body text; also the dark bands of the Bold design.", () => _text, value => _text = value),
        ];

    [Parameter]
    public Guid ClientId { get; set; }

    public void Dispose()
    {
        if (_token is not null)
        {
            Previews.End(ClientId, _token);
        }
    }

    protected override Task OnParametersSetAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _details = await Handler.LoadAsync(ClientId, CancellationToken.None);
        _notFound = _details is null;
        if (_details is null)
        {
            return;
        }

        var theme = _details.Theme;
        _design = theme.Design;
        (_primary, _background, _text) = (theme.PrimaryColor.ToString(), theme.BackgroundColor.ToString(), theme.TextColor.ToString());
        (_heroHeading, _heroText, _aboutHeading, _aboutText) = (theme.HeroHeading, theme.HeroText, theme.AboutHeading, theme.AboutText);
        (_phone, _email, _facebookUrl, _instagramUrl) = (theme.ContactPhone, theme.ContactEmail, theme.FacebookUrl, theme.InstagramUrl);
        _pictures.Clear();
        _changedPictures.Clear();
        foreach (var image in Enum.GetValues<BrandingImage>())
        {
            if (theme.ImageKey(image) is { } key)
            {
                _pictures[image] = new DraftPicture(key, null);
            }
        }

        _error = null;
        Refresh();
    }

    private Task ResetAsync() => LoadAsync();

    private void DesignChanged(SiteDesign design)
    {
        _design = design;
        Refresh();
    }

    private void ColorChanged(ColorField field, string? value)
    {
        field.Set(value?.Trim());
        Refresh();
    }

    private void UseDefaultColors()
    {
        var defaults = ThemeColors.DefaultsFor(_design);
        (_primary, _background, _text) = (defaults.Primary.ToString(), defaults.Background.ToString(), defaults.Text.ToString());
        Refresh();
    }

    private async Task PictureChosenAsync(BrandingImage image, IBrowserFile? file)
    {
        if (file is null)
        {
            return;
        }

        _error = null;
        UploadedFile upload;
        try
        {
            // One byte more than allowed, so the handler can refuse an oversized picture with its own message.
            await using var stream = file.OpenReadStream(BrandingHandler.MaxImageBytes + 1);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            upload = new UploadedFile(file.Name, buffer.ToArray());
        }
        catch (IOException)
        {
            _error = BrandingHandler.ImageRule(image);
            return;
        }

        var prepared = Handler.PrepareImage(image, upload);
        if (!prepared.Succeeded)
        {
            _error = prepared.Error;
            return;
        }

        _pictures[image] = new DraftPicture(null, prepared.Value);
        _changedPictures.Add(image);
        Refresh();
    }

    private void RemovePicture(BrandingImage image)
    {
        _pictures.Remove(image);
        _changedPictures.Add(image);
        Refresh();
    }

    private async Task SaveAsync()
    {
        _saving = true;
        _error = null;
        try
        {
            var changes = _changedPictures.ToDictionary(
                image => image,
                image => _pictures.TryGetValue(image, out var picture) && picture.Upload is { } upload ? new ImageChange(upload) : ImageChange.Remove);
            var saved = await Handler.SaveAsync(ClientId, Input(), changes, CancellationToken.None);
            if (!saved.Succeeded)
            {
                _error = saved.Error;
                return;
            }

            Snackbar.Add("Saved. The client's site shows the new design now.", Severity.Success);
            await LoadAsync();
        }
        finally
        {
            _saving = false;
        }
    }

    /// <summary>Puts the current edits in the preview and reloads the preview frame.</summary>
    private void Refresh()
    {
        var validated = BrandingHandler.Validate(Input());
        _colorProblem = null;
        if (HexColor.TryParse(_primary, out var primary) && HexColor.TryParse(_background, out var background) && HexColor.TryParse(_text, out var text))
        {
            _lastReadableColors = new ThemeColors(primary, background, text);
            _colorProblem = _lastReadableColors.FindReadabilityProblem();
        }
        else
        {
            _colorProblem = "Each color is a hex code such as #0f766e.";
        }

        _error = validated.Succeeded || validated.Error == _colorProblem ? null : validated.Error;

        var draft = new BrandingDraft(
            _design,
            _lastReadableColors,
            new ThemeTexts(_heroHeading, _heroText, _aboutHeading, _aboutText).Cleaned(),
            new ThemeContact(_phone, _email, _facebookUrl, _instagramUrl).Cleaned(),
            new Dictionary<BrandingImage, DraftPicture>(_pictures),
            ++_revision);
        if (_token is null)
        {
            _token = Previews.Start(ClientId, draft);
        }
        else
        {
            Previews.Update(ClientId, _token, draft);
        }

        _previewUrl = $"{BrandingPreviewEndpoints.PagePath(ClientId, _token)}?r={_revision}";
    }

    private BrandingInput Input() =>
        new(_design, _primary, _background, _text, new ThemeTexts(_heroHeading, _heroText, _aboutHeading, _aboutText), new ThemeContact(_phone, _email, _facebookUrl, _instagramUrl));

    private string PictureState(BrandingImage image) =>
        !_pictures.TryGetValue(image, out var picture) ? (_changedPictures.Contains(image) ? "Removed when you save" : "None")
        : picture.Upload is not null ? "New, shown in the preview"
        : "Saved";

    private static string PictureLabel(BrandingImage image) => image switch
    {
        BrandingImage.Logo => "Logo (shown instead of the name; a transparent PNG works best)",
        BrandingImage.Hero => "Hero picture (wide, landscape)",
        _ => "About picture",
    };

    /// <summary>One of the three color inputs, with its text box and color picker kept in step.</summary>
    private sealed record ColorField(string Label, string Help, Func<string?> Get, Action<string?> Set)
    {
        /// <summary>The picker needs a full <c>#rrggbb</c> value even while the text box holds something else.</summary>
        public string Swatch() => HexColor.TryParse(Get(), out var color) ? color.ToString() : "#000000";
    }
}
