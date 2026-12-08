using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Application.Tests.Catalog;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.Tests.SuperAdmin;

public sealed class BrandingHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 2, 0, 0, TimeSpan.Zero);
    private static readonly byte[] _jpegUpload = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    private readonly FakeClientStore _store = new();
    private readonly FakeFileStorage _files = new();
    private readonly FakeImageProcessor _images = new();
    private readonly FakeAuditLog _audit = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly Client _client;

    public BrandingHandlerTests() => _client = _store.AddClient("bella");

    [Fact]
    public async Task Saving_sets_the_design_colors_text_and_contact_and_is_audited()
    {
        var input = Input() with
        {
            Design = SiteDesign.Elegant,
            Texts = new ThemeTexts("Unhurried care", "Two branches.", "Since 2015", "Line one\nLine two"),
            Contact = new ThemeContact("0917 555 0100", " hello@bella.example ", "https://facebook.com/bella", null),
        };

        var result = await Handler().SaveAsync(_client.Id, input, NoPictures(), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var theme = _store.Themes.Should().ContainSingle().Subject;
        theme.Design.Should().Be(SiteDesign.Elegant);
        theme.Colors.Should().Be(new ThemeColors(HexColor.Parse("#1d4ed8"), HexColor.White, HexColor.Parse("#111111")));
        theme.Texts.Should().Be(input.Texts);
        theme.ContactEmail.Should().Be("hello@bella.example");
        theme.UpdatedUtc.Should().Be(_now);
        _audit.Entries.Should().ContainSingle().Which.Should().Be((
            _client.Id, "client.design_changed", "Saved the site design: Elegant, colors #1d4ed8, #ffffff, #111111.", _client.Id));
    }

    [Theory]
    [InlineData("#zzzzzz", "#ffffff", "#111111", "Each color is a hex code")]
    [InlineData("#1d4ed8", "#ffffff", "#dddddd", "hard to read")]
    public async Task Unreadable_or_invalid_colors_are_refused(string primary, string background, string text, string message)
    {
        var result = await Handler().SaveAsync(_client.Id, Input() with { PrimaryColor = primary, BackgroundColor = background, TextColor = text }, NoPictures(), _cancellationToken);

        result.Error.Should().Contain(message);
        _store.Themes.Should().BeEmpty();
    }

    [Fact]
    public void Text_and_contact_details_are_checked()
    {
        BrandingHandler.Validate(Input() with { Texts = new ThemeTexts(new string('a', 121), null, null, null) }).Error.Should().Be("The hero heading is at most 120 characters.");
        BrandingHandler.Validate(Input() with { Texts = new ThemeTexts(null, null, null, new string('a', 2001)) }).Error.Should().Be("The about text is at most 2000 characters.");
        BrandingHandler.Validate(Input() with { Contact = new ThemeContact(null, "not an email", null, null) }).Error.Should().Contain("business email");
        BrandingHandler.Validate(Input() with { Contact = new ThemeContact(null, null, "javascript:alert(1)", null) }).Error.Should().Contain("https://");
        BrandingHandler.Validate(Input() with { Contact = new ThemeContact(null, null, null, "http://instagram.com/bella") }).Error.Should().Contain("https://");
        BrandingHandler.Validate(Input() with { Design = (SiteDesign)7 }).Error.Should().Be("Choose one of the three designs.");
    }

    [Fact]
    public void A_logo_is_kept_as_a_png_and_photos_become_jpegs_within_their_limits()
    {
        var logo = Handler().PrepareImage(BrandingImage.Logo, new UploadedFile("logo.png", _jpegUpload));
        var hero = Handler().PrepareImage(BrandingImage.Hero, new UploadedFile("hero.jpg", _jpegUpload));

        logo.Value!.Type.Should().Be(FileTypes.Png);
        hero.Value!.Type.Should().Be(FileTypes.Jpeg);
        _images.Fitted.Should().Equal((800, 300, ImageFormat.Png), (2400, 1600, ImageFormat.Jpeg));
    }

    [Fact]
    public void Uploads_are_checked_by_content_and_size()
    {
        var handler = Handler();

        handler.PrepareImage(BrandingImage.Logo, new UploadedFile("logo.png", "<svg onload=alert(1)>"u8.ToArray())).Error.Should().Be(BrandingHandler.ImageRule(BrandingImage.Logo));
        handler.PrepareImage(BrandingImage.Hero, new UploadedFile("hero.jpg", "%PDF-1.7"u8.ToArray())).Error.Should().Contain("hero picture");
        handler.PrepareImage(BrandingImage.About, new UploadedFile("big.jpg", [.. _jpegUpload, .. new byte[BrandingHandler.MaxImageBytes]])).Error.Should().Contain("at most 8 MB");
        handler.PrepareImage(BrandingImage.About, new UploadedFile("empty.jpg", [])).Succeeded.Should().BeFalse();
        _images.CanRead = false;
        handler.PrepareImage(BrandingImage.About, new UploadedFile("broken.jpg", _jpegUpload)).Succeeded.Should().BeFalse("a file that only starts like a JPEG is refused");
    }

    [Fact]
    public async Task A_new_picture_is_stored_under_the_client_and_the_one_it_replaces_is_deleted_after_saving()
    {
        var handler = Handler();
        var first = handler.PrepareImage(BrandingImage.Hero, new UploadedFile("a.jpg", _jpegUpload)).Value!;
        await handler.SaveAsync(_client.Id, Input(), new Dictionary<BrandingImage, ImageChange> { [BrandingImage.Hero] = new(first) }, _cancellationToken);
        var firstKey = _store.Themes.Single().HeroImageKey!;

        var second = handler.PrepareImage(BrandingImage.Hero, new UploadedFile("b.jpg", _jpegUpload)).Value!;
        var result = await handler.SaveAsync(_client.Id, Input(), new Dictionary<BrandingImage, ImageChange> { [BrandingImage.Hero] = new(second) }, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var secondKey = _store.Themes.Single().HeroImageKey!;
        firstKey.Should().StartWith($"{_client.Id}/branding/").And.EndWith(".jpg");
        secondKey.Should().NotBe(firstKey);
        _files.Deleted.Should().Equal(firstKey);
        _files.Stored.Keys.Should().Equal(secondKey);
        _audit.Entries.Last().Summary.Should().EndWith(", new hero picture.");
    }

    [Fact]
    public async Task Removing_a_picture_deletes_its_file_and_keeps_the_others()
    {
        var handler = Handler();
        var logo = handler.PrepareImage(BrandingImage.Logo, new UploadedFile("logo.png", _jpegUpload)).Value!;
        var about = handler.PrepareImage(BrandingImage.About, new UploadedFile("about.jpg", _jpegUpload)).Value!;
        await handler.SaveAsync(_client.Id, Input(), new Dictionary<BrandingImage, ImageChange> { [BrandingImage.Logo] = new(logo), [BrandingImage.About] = new(about) }, _cancellationToken);
        var logoKey = _store.Themes.Single().LogoKey;

        await handler.SaveAsync(_client.Id, Input(), new Dictionary<BrandingImage, ImageChange> { [BrandingImage.About] = ImageChange.Remove }, _cancellationToken);

        var theme = _store.Themes.Single();
        theme.AboutImageKey.Should().BeNull();
        theme.LogoKey.Should().Be(logoKey);
        _files.Stored.Keys.Should().Equal(logoKey);
        _audit.Entries.Last().Summary.Should().EndWith(", removed the about picture.");
    }

    [Fact]
    public async Task A_failed_save_deletes_the_new_files_and_keeps_the_old()
    {
        var handler = Handler();
        _store.ThemeSaveFailure = "Someone else saved this design at the same time.";
        var hero = handler.PrepareImage(BrandingImage.Hero, new UploadedFile("a.jpg", _jpegUpload)).Value!;

        var result = await handler.SaveAsync(_client.Id, Input(), new Dictionary<BrandingImage, ImageChange> { [BrandingImage.Hero] = new(hero) }, _cancellationToken);

        result.Error.Should().Be("Someone else saved this design at the same time.");
        _files.Stored.Should().BeEmpty();
        _files.Deleted.Should().ContainSingle();
        _audit.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task An_unknown_client_has_no_design_to_load_or_save()
    {
        (await Handler().LoadAsync(Guid.NewGuid(), _cancellationToken)).Should().BeNull();
        (await Handler().SaveAsync(Guid.NewGuid(), Input(), NoPictures(), _cancellationToken)).Error.Should().Be("That client no longer exists.");
    }

    [Fact]
    public async Task A_client_without_a_saved_design_loads_the_default()
    {
        var details = await Handler().LoadAsync(_client.Id, _cancellationToken);

        details!.ClientName.Should().Be(_client.Name);
        details.Theme.Design.Should().Be(SiteDesign.Fresh);
    }

    private static BrandingInput Input() =>
        new(SiteDesign.Bold, "#1d4ed8", "#ffffff", "#111111", ThemeTexts.None, ThemeContact.None);

    private static Dictionary<BrandingImage, ImageChange> NoPictures() => [];

    private BrandingHandler Handler() => new(_store, _files, _images, _audit, new FixedTimeProvider(_now));
}
