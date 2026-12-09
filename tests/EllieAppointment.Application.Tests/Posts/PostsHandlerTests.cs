using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Posts;
using EllieAppointment.Application.Tests.Catalog;
using EllieAppointment.Application.Tests.Files;
using EllieAppointment.Application.Tests.SuperAdmin;
using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Application.Tests.Posts;

public sealed class PostsHandlerTests
{
    private static readonly Guid _clientId = Guid.CreateVersion7();
    private static readonly DateTimeOffset _now = new(2026, 12, 9, 2, 0, 0, TimeSpan.Zero);

    private readonly FakePostStore _store = new(_clientId);
    private readonly SettableCurrentAdmin _currentAdmin = new() { Admin = new CurrentAdminInfo(Guid.NewGuid(), "Olivia Owner", AccountKind.Owner) };
    private readonly FakeFileStorage _files = new();
    private readonly FakeImageProcessor _images = new();
    private readonly FakeAuditLog _audit = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly PostSettings _settings = new(MaxImagesPerPost: 3, StorageMegabytes: 1, UploadsPerMinute: 100);
    private UploadThrottle _throttle = new(100, TimeProvider.System);

    [Fact]
    public async Task The_owner_writes_a_draft_with_an_address_from_its_title()
    {
        var created = await Handler().CreateAsync(new PostInput(" Summer promo ", "**Half price** cuts."), _cancellationToken);
        var second = await Handler().CreateAsync(new PostInput("Summer promo", null), _cancellationToken);

        var post = _store.Posts[0];
        (post.Id, post.Title, post.Slug, post.Status, post.ClientId).Should().Be((created.Value, "Summer promo", "summer-promo", PostStatus.Draft, _clientId));
        _store.Posts[1].Slug.Should().Be("summer-promo-2");
        _audit.Entries[0].Should().Be(((Guid?)_clientId, "post.created", "Wrote the draft Summer promo.", (Guid?)created.Value));
        second.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task A_title_and_text_are_checked()
    {
        (await Handler().CreateAsync(new PostInput(" ", null), _cancellationToken)).Error.Should().Contain("Enter a title");
        (await Handler().CreateAsync(new PostInput("Hi", new string('a', Post.MaxBodyLength + 1)), _cancellationToken)).Error.Should().Contain("at most 20,000 characters");
        _store.Posts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_title_moves_a_drafts_address_but_not_a_published_posts()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;

        await Handler().SaveAsync(id, new PostInput("Holiday hours", "Closed on the 25th."), _cancellationToken);
        _store.Posts[0].Slug.Should().Be("holiday-hours");

        await Handler().PublishAsync(id, _cancellationToken);
        await Handler().SaveAsync(id, new PostInput("Holiday opening hours", null), _cancellationToken);

        (_store.Posts[0].Title, _store.Posts[0].Slug, _store.Posts[0].IsPublished).Should().Be(("Holiday opening hours", "holiday-hours", true));
        _audit.Entries.Select(entry => entry.Action).Should().Equal("post.created", "post.updated", "post.published", "post.updated");
    }

    [Fact]
    public async Task Branch_managers_cannot_manage_posts()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        _currentAdmin.Admin = new CurrentAdminInfo(Guid.NewGuid(), "Mario Manager", AccountKind.BranchManager);

        (await Handler().ListAsync(_cancellationToken)).Error.Should().Contain("Only the business owner");
        (await Handler().GetAsync(id, _cancellationToken)).Error.Should().Contain("Only the business owner");
        (await Handler().PublishAsync(id, _cancellationToken)).Error.Should().Contain("Only the business owner");
        (await Handler().DeleteAsync(id, _cancellationToken)).Error.Should().Contain("Only the business owner");
        _store.Posts.Single().IsPublished.Should().BeFalse();
    }

    [Fact]
    public async Task With_the_module_off_nothing_can_be_done_and_the_posts_are_kept()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        _store.Module = new PostModule(false, null);

        (await Handler().CheckAccessAsync(_cancellationToken)).Should().Be(PostsHandler.ModuleOff);
        (await Handler().ListAsync(_cancellationToken)).Error.Should().Be(PostsHandler.ModuleOff);
        (await Handler().CreateAsync(new PostInput("Another", null), _cancellationToken)).Error.Should().Be(PostsHandler.ModuleOff);
        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Error.Should().Be(PostsHandler.ModuleOff);
        _store.Posts.Should().ContainSingle();
    }

    [Fact]
    public async Task A_picture_is_stored_as_a_web_size_and_a_thumbnail_and_the_first_is_the_cover()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;

        var added = await Handler().AddImageAsync(id, Upload(FileTypesTests.PngBytes), _cancellationToken);

        added.Succeeded.Should().BeTrue(added.Error);
        var image = _store.Posts[0].Images.Single();
        (image.Id, _store.Posts[0].CoverImageId).Should().Be((added.Value, (Guid?)added.Value));
        _files.Stored.Keys.Should().BeEquivalentTo([image.FileKey, image.ThumbnailKey]);
        _files.Stored.Keys.Should().OnlyContain(key => key.StartsWith($"{_clientId}/posts/") && key.EndsWith(".jpg"));
        image.SizeBytes.Should().Be(2 * FakeImageProcessor.Jpeg.Length);
        _images.Fitted.Should().Equal((1600, 1600, ImageFormat.Jpeg), (600, 600, ImageFormat.Jpeg));
    }

    [Fact]
    public async Task A_picture_over_2_MB_is_refused_with_a_friendly_message()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        var tooBig = new byte[PostSettings.MaxUploadBytes + 1];
        FileTypesTests.JpegBytes.CopyTo(tooBig, 0);
        var justRight = new byte[PostSettings.MaxUploadBytes];
        FileTypesTests.JpegBytes.CopyTo(justRight, 0);

        (await Handler().AddImageAsync(id, Upload(tooBig), _cancellationToken)).Error.Should().Be(PostsHandler.PictureRule);
        (await Handler().AddImageAsync(id, Upload(justRight), _cancellationToken)).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("gif")]
    [InlineData("pdf")]
    [InlineData("html")]
    [InlineData("empty")]
    public async Task Only_jpg_png_and_webp_content_is_accepted_whatever_the_file_is_called(string content)
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        var bytes = content switch
        {
            "gif" => "GIF89a....."u8.ToArray(),
            "pdf" => FileTypesTests.PdfBytes,
            "html" => "<html><script>alert(1)</script></html>"u8.ToArray(),
            _ => [],
        };

        var result = await Handler().AddImageAsync(id, new UploadedFile("photo.jpg", bytes), _cancellationToken);

        result.Error.Should().Be(PostsHandler.PictureRule);
        _files.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task A_file_that_only_starts_like_a_picture_is_refused()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        _images.CanRead = false;

        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Error.Should().Be(PostsHandler.PictureRule);
        _files.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task A_post_has_a_picture_limit()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        for (var count = 0; count < 3; count++)
        {
            (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Succeeded.Should().BeTrue();
        }

        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Error.Should().Contain("at most 3 pictures");
        _files.Stored.Should().HaveCount(6);
    }

    [Fact]
    public async Task The_clients_picture_space_is_enforced_with_its_own_limit_first()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        var other = (await Handler().CreateAsync(new PostInput("Other", null), _cancellationToken)).Value;
        _store.Posts[1].AddImage("big", "big-thumb", (1024 * 1024) - 10, 10, _now);

        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Error.Should().Contain("no space left").And.Contain("1.0 of 1 MB");
        _files.Stored.Should().BeEmpty();

        _store.Module = new PostModule(true, 2);
        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().ListAsync(_cancellationToken)).Value!.Storage.LimitBytes.Should().Be(2 * 1024 * 1024);
        other.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Uploads_are_limited_per_client_per_minute()
    {
        _throttle = new UploadThrottle(1, TimeProvider.System);
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;

        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Error.Should().Be(PostsHandler.TooManyUploads);
    }

    [Fact]
    public async Task Stored_files_are_deleted_when_the_post_cannot_be_saved()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        _store.UpdateFailure = PostMessages.ChangedElsewhere;

        (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Error.Should().Be(PostMessages.ChangedElsewhere);

        _files.Stored.Should().BeEmpty();
        _files.Deleted.Should().HaveCount(2);
    }

    [Fact]
    public async Task Removing_a_picture_or_deleting_the_post_deletes_the_files()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        var first = (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Value;
        await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken);

        (await Handler().RemoveImageAsync(id, first, _cancellationToken)).Succeeded.Should().BeTrue();
        _files.Stored.Should().HaveCount(2);

        (await Handler().DeleteAsync(id, _cancellationToken)).Succeeded.Should().BeTrue();
        _files.Stored.Should().BeEmpty();
        _store.Posts.Should().BeEmpty();
        _audit.Entries.Last().Summary.Should().Be("Deleted the post Promo and its 1 pictures.");
    }

    [Fact]
    public async Task Pictures_are_described_reordered_and_chosen_as_cover()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", null), _cancellationToken)).Value;
        var first = (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Value;
        var second = (await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken)).Value;

        (await Handler().SetImageAltTextAsync(id, first, "Our new chairs", _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().MoveImageAsync(id, second, -1, _cancellationToken)).Succeeded.Should().BeTrue();
        (await Handler().SetCoverAsync(id, null, _cancellationToken)).Succeeded.Should().BeTrue();

        var details = (await Handler().GetAsync(id, _cancellationToken)).Value!;
        details.Images.Select(image => image.Id).Should().Equal(second, first);
        details.Images[1].AltText.Should().Be("Our new chairs");
        details.Cover.Should().BeNull();
        details.MaxImages.Should().Be(3);
    }

    [Fact]
    public async Task Another_clients_post_is_never_found()
    {
        var foreign = new Post("Theirs", "theirs", null, _now);
        foreign.AssignToClient(Guid.CreateVersion7());

        (await Handler().GetAsync(foreign.Id, _cancellationToken)).Error.Should().Be(PostMessages.NotFound);
        (await Handler().PublishAsync(foreign.Id, _cancellationToken)).Error.Should().Be(PostMessages.NotFound);
    }

    [Fact]
    public async Task The_owner_previews_a_draft_and_sees_times_on_the_business_clock()
    {
        var id = (await Handler().CreateAsync(new PostInput("Promo", "**Half price** cuts."), _cancellationToken)).Value;
        await Handler().AddImageAsync(id, Upload(FileTypesTests.JpegBytes), _cancellationToken);

        var preview = await Handler().PreviewAsync(id, _cancellationToken);
        await Handler().PublishAsync(id, _cancellationToken);
        var listed = (await Handler().ListAsync(_cancellationToken)).Value!.Posts.Single();

        (preview.Value!.Title, preview.Value.PublishedOn, preview.Value.Cover?.Id).Should().Be(("Promo", (DateOnly?)null, _store.Posts[0].CoverImageId));
        preview.Value.Blocks.Should().ContainSingle();
        listed.Published.Should().Be(new DateTime(2026, 12, 9, 10, 0, 0), "Manila is 8 hours ahead of UTC");
        listed.Updated.Should().BeCloseTo(new DateTime(2026, 12, 9, 10, 0, 0), TimeSpan.FromMilliseconds(1));
        (await Handler().PreviewAsync(Guid.CreateVersion7(), _cancellationToken)).Error.Should().Be(PostMessages.NotFound);
        _store.Module = new PostModule(false, null);
        (await Handler().PreviewAsync(id, _cancellationToken)).Error.Should().Be(PostsHandler.ModuleOff);
    }

    private PostsHandler Handler() =>
        new(_store, new BranchAccess(_currentAdmin, new FakeCatalogStore(_clientId)), new FixedClient(_clientId), _audit, _files, _images, _throttle, _settings, new FixedTimeProvider(_now));

    private static UploadedFile Upload(byte[] content) => new("photo.jpg", content);
}
