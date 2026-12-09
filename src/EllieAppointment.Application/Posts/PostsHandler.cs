using System.Globalization;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Application.Posts;

/// <param name="Title">Plain text.</param>
/// <param name="Body">In the format of <see cref="PostText"/>; optional.</param>
public sealed record PostInput(string? Title, string? Body);

/// <param name="Id">The post.</param>
/// <param name="Title">Its title.</param>
/// <param name="Slug">Its address on the site.</param>
/// <param name="Status">Draft or published.</param>
/// <param name="Published">When it was first published, on the client's clock.</param>
/// <param name="Updated">When it last changed, on the client's clock.</param>
/// <param name="ImageCount">How many pictures it has.</param>
/// <param name="Cover">Its cover picture, or null.</param>
public sealed record PostSummary(Guid Id, string Title, string Slug, PostStatus Status, DateTime? Published, DateTime Updated, int ImageCount, Guid? Cover);

/// <param name="Posts">Drafts first, then the newest.</param>
/// <param name="Storage">The picture space used and allowed.</param>
public sealed record PostsOverview(IReadOnlyList<PostSummary> Posts, PostStorage Storage);

/// <param name="UsedBytes">What the client's post pictures use.</param>
/// <param name="LimitBytes">What they may use.</param>
public sealed record PostStorage(long UsedBytes, long LimitBytes)
{
    public string Describe() => string.Create(CultureInfo.InvariantCulture, $"{UsedBytes / 1024d / 1024d:0.0} of {LimitBytes / 1024 / 1024} MB");
}

/// <param name="Id">The picture.</param>
/// <param name="AltText">Its description, or null.</param>
/// <param name="SizeBytes">Its stored files together.</param>
public sealed record PostImageDetails(Guid Id, string? AltText, long SizeBytes);

/// <param name="Id">The post.</param>
/// <param name="Title">Its title.</param>
/// <param name="Slug">Its address on the site.</param>
/// <param name="CanChangeSlug">False once it was ever published.</param>
/// <param name="Body">Its text.</param>
/// <param name="Status">Draft or published.</param>
/// <param name="Published">When it was first published, on the client's clock.</param>
/// <param name="Updated">When it last changed, on the client's clock.</param>
/// <param name="Cover">Its cover picture, or null.</param>
/// <param name="Images">In order.</param>
/// <param name="MaxImages">How many pictures a post may have.</param>
/// <param name="Storage">The client's picture space.</param>
public sealed record PostDetails(
    Guid Id,
    string Title,
    string Slug,
    bool CanChangeSlug,
    string? Body,
    PostStatus Status,
    DateTime? Published,
    DateTime Updated,
    Guid? Cover,
    IReadOnlyList<PostImageDetails> Images,
    int MaxImages,
    PostStorage Storage);

/// <summary>
/// The owner's posts: write, publish, unpublish, delete, and pictures. Posts belong to the whole business, like its
/// services, so branch managers do not manage them. Everything is refused while the super-admin has the Posts module
/// switched off; the posts themselves are kept.
/// <para>
/// A picture is checked by its content (JPG, PNG, or WebP, at most 2 MB as uploaded), re-encoded as a web size and a
/// thumbnail (which also drops its metadata, such as a phone's GPS location), and counted against the client's
/// picture space. Its files are stored under <c>{clientId}/posts/</c> before the post is saved and deleted again if
/// the save fails; a removed picture's files are deleted after the save.
/// </para>
/// </summary>
public sealed class PostsHandler(
    IPostStore store,
    BranchAccess access,
    IClientContext clientContext,
    IAuditLog audit,
    IFileStorage files,
    IImageProcessor images,
    UploadThrottle uploadThrottle,
    PostSettings settings,
    TimeProvider timeProvider)
{
    public const string Folder = "posts";
    public const int WebSize = 1600;
    public const int ThumbnailSize = 600;
    public const string ModuleOff = "Posts are not switched on for your business. Contact us to switch them on.";
    public const string PictureRule = "A picture must be a JPG, PNG, or WebP image of at most 2 MB.";
    public const string TooManyUploads = "You are adding pictures very quickly. Wait a minute, then try again.";

    private static readonly DetectedFileType[] _pictureTypes = [FileTypes.Jpeg, FileTypes.Png, FileTypes.WebP];

    /// <returns>Null when the signed-in admin may use posts, otherwise why not.</returns>
    public async Task<string?> CheckAccessAsync(CancellationToken cancellationToken) =>
        await AccessAsync(cancellationToken) is { Error: { } error } ? error : null;

    public async Task<Result<PostsOverview>> ListAsync(CancellationToken cancellationToken)
    {
        var allowed = await AccessAsync(cancellationToken);
        if (!allowed.Succeeded)
        {
            return Result.Failure<PostsOverview>(allowed.Error!);
        }

        var zone = LocalTimes.Zone(allowed.Value!.TimeZone);
        var posts = (await store.ListAsync(cancellationToken))
            .Select(post => new PostSummary(
                post.Id, post.Title, post.Slug, post.Status, Local(zone, post.PublishedUtc), LocalTimes.ToLocal(zone, post.UpdatedUtc), post.Images.Count, post.CoverImageId))
            .ToList();
        return Result.Of(new PostsOverview(posts, await StorageAsync(allowed.Value!, cancellationToken)));
    }

    public async Task<Result<PostDetails>> GetAsync(Guid postId, CancellationToken cancellationToken)
    {
        var allowed = await AccessAsync(cancellationToken);
        if (!allowed.Succeeded)
        {
            return Result.Failure<PostDetails>(allowed.Error!);
        }

        if (await store.FindAsync(postId, cancellationToken) is not { } post)
        {
            return Result.Failure<PostDetails>(PostMessages.NotFound);
        }

        var zone = LocalTimes.Zone(allowed.Value!.TimeZone);
        return Result.Of(new PostDetails(
            post.Id,
            post.Title,
            post.Slug,
            post.CanChangeSlug,
            post.Body,
            post.Status,
            Local(zone, post.PublishedUtc),
            LocalTimes.ToLocal(zone, post.UpdatedUtc),
            post.CoverImageId,
            post.Images.Select(image => new PostImageDetails(image.Id, image.AltText, image.SizeBytes)).ToList(),
            settings.MaxImagesPerPost,
            await StorageAsync(allowed.Value!, cancellationToken)));
    }

    /// <summary>The post as the site shows it, also while it is a draft, for the owner's preview.</summary>
    public async Task<Result<SitePost>> PreviewAsync(Guid postId, CancellationToken cancellationToken)
    {
        var allowed = await AccessAsync(cancellationToken);
        if (!allowed.Succeeded)
        {
            return Result.Failure<SitePost>(allowed.Error!);
        }

        return await store.FindAsync(postId, cancellationToken) is { } post
            ? Result.Of(SitePosts.ToSitePost(post, allowed.Value!.TimeZone))
            : Result.Failure<SitePost>(PostMessages.NotFound);
    }

    /// <returns>The new draft's ID.</returns>
    public async Task<Result<Guid>> CreateAsync(PostInput input, CancellationToken cancellationToken)
    {
        if (await CheckAccessAsync(cancellationToken) is { } denied)
        {
            return Result.Failure<Guid>(denied);
        }

        if (Validate(input) is { } invalid)
        {
            return Result.Failure<Guid>(invalid);
        }

        var now = timeProvider.GetUtcNow();
        var post = new Post(input.Title!, Post.SlugFor(input.Title!, await store.SlugsAsync(cancellationToken)), input.Body, now);
        var added = await store.AddAsync(post, cancellationToken);
        if (!added.Succeeded)
        {
            return Result.Failure<Guid>(added.Error!);
        }

        await RecordAsync(AuditActions.PostCreated, $"Wrote the draft {post.Title}.", post.Id, cancellationToken);
        return Result.Of(post.Id);
    }

    /// <summary>Saves the title and text. A post that was never published also gets an address from its new title.</summary>
    public async Task<Result> SaveAsync(Guid postId, PostInput input, CancellationToken cancellationToken)
    {
        if (Validate(input) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        var taken = await store.SlugsAsync(cancellationToken);
        return await ChangeAsync(postId, AuditActions.PostUpdated, "Saved the post {0}.", (post, now) =>
        {
            var titleChanged = post.Title != input.Title!.Trim();
            post.Edit(input.Title!, input.Body, now);
            if (titleChanged && post.CanChangeSlug)
            {
                post.ChangeSlug(Post.SlugFor(post.Title, taken.Where(slug => slug != post.Slug).ToHashSet()), now);
            }

            return Result.Success;
        }, cancellationToken);
    }

    public Task<Result> PublishAsync(Guid postId, CancellationToken cancellationToken) =>
        ChangeAsync(postId, AuditActions.PostPublished, "Published the post {0}.", (post, now) =>
        {
            post.Publish(now);
            return Result.Success;
        }, cancellationToken);

    public Task<Result> UnpublishAsync(Guid postId, CancellationToken cancellationToken) =>
        ChangeAsync(postId, AuditActions.PostUnpublished, "Unpublished the post {0}.", (post, now) =>
        {
            post.Unpublish(now);
            return Result.Success;
        }, cancellationToken);

    /// <summary>Deletes the post and its pictures' files.</summary>
    public async Task<Result> DeleteAsync(Guid postId, CancellationToken cancellationToken)
    {
        if (await CheckAccessAsync(cancellationToken) is { } denied)
        {
            return Result.Failure(denied);
        }

        if (await store.DeleteAsync(postId, cancellationToken) is not { } deleted)
        {
            return Result.Failure(PostMessages.NotFound);
        }

        await DeleteFilesAsync(deleted.Images, cancellationToken);
        await RecordAsync(AuditActions.PostDeleted, $"Deleted the post {deleted.Title} and its {deleted.Images.Count} pictures.", postId, cancellationToken);
        return Result.Success;
    }

    /// <returns>The new picture's ID.</returns>
    public async Task<Result<Guid>> AddImageAsync(Guid postId, UploadedFile upload, CancellationToken cancellationToken)
    {
        var allowed = await AccessAsync(cancellationToken);
        if (!allowed.Succeeded)
        {
            return Result.Failure<Guid>(allowed.Error!);
        }

        if (upload.Content.Length is 0 or > PostSettings.MaxUploadBytes || FileTypes.Detect(upload.Content) is not { } type || !_pictureTypes.Contains(type))
        {
            return Result.Failure<Guid>(PictureRule);
        }

        if (await store.FindAsync(postId, cancellationToken) is not { } post)
        {
            return Result.Failure<Guid>(PostMessages.NotFound);
        }

        if (post.Images.Count >= settings.MaxImagesPerPost)
        {
            return Result.Failure<Guid>($"A post can have at most {settings.MaxImagesPerPost} pictures. Remove one before adding another.");
        }

        if (!uploadThrottle.TryAcquire(post.ClientId))
        {
            return Result.Failure<Guid>(TooManyUploads);
        }

        if (images.FitWithin(upload.Content, WebSize, WebSize, ImageFormat.Jpeg) is not { } web
            || images.FitWithin(upload.Content, ThumbnailSize, ThumbnailSize, ImageFormat.Jpeg) is not { } thumbnail)
        {
            return Result.Failure<Guid>(PictureRule);
        }

        var storage = await StorageAsync(allowed.Value!, cancellationToken);
        var size = (long)web.Length + thumbnail.Length;
        if (storage.UsedBytes + size > storage.LimitBytes)
        {
            return Result.Failure<Guid>(
                $"There is no space left for this picture: your post pictures use {storage.Describe()}. Remove pictures you no longer need, or contact us for more space.");
        }

        var webKey = await SaveFileAsync(post.ClientId, web, cancellationToken);
        var thumbnailKey = await SaveFileAsync(post.ClientId, thumbnail, cancellationToken);
        Guid imageId = default;
        var result = await ChangeAsync(postId, AuditActions.PostPicturesChanged, "Added a picture to the post {0}.", (changed, now) =>
        {
            var added = changed.AddImage(webKey, thumbnailKey, size, settings.MaxImagesPerPost, now);
            imageId = added.Value?.Id ?? default;
            return added;
        }, cancellationToken);

        if (!result.Succeeded)
        {
            await files.DeleteAsync(webKey, cancellationToken);
            await files.DeleteAsync(thumbnailKey, cancellationToken);
            return Result.Failure<Guid>(result.Error!);
        }

        return Result.Of(imageId);
    }

    public async Task<Result> RemoveImageAsync(Guid postId, Guid imageId, CancellationToken cancellationToken)
    {
        PostImage? removed = null;
        var result = await ChangeAsync(postId, AuditActions.PostPicturesChanged, "Removed a picture from the post {0}.", (post, now) =>
        {
            removed = post.RemoveImage(imageId, now);
            return removed is null ? Result.Failure("That picture is no longer part of this post. Reload the page.") : Result.Success;
        }, cancellationToken);

        if (result.Succeeded)
        {
            await DeleteFilesAsync([removed!], cancellationToken);
        }

        return result;
    }

    public Task<Result> SetImageAltTextAsync(Guid postId, Guid imageId, string? altText, CancellationToken cancellationToken) =>
        ChangeAsync(postId, AuditActions.PostPicturesChanged, "Described a picture of the post {0}.", (post, now) => post.SetAltText(imageId, altText, now), cancellationToken);

    /// <param name="postId">The post.</param>
    /// <param name="imageId">The picture.</param>
    /// <param name="direction">Negative for earlier, positive for later.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public Task<Result> MoveImageAsync(Guid postId, Guid imageId, int direction, CancellationToken cancellationToken) =>
        ChangeAsync(postId, AuditActions.PostPicturesChanged, "Reordered the pictures of the post {0}.", (post, now) => post.MoveImage(imageId, direction, now), cancellationToken);

    /// <param name="postId">The post.</param>
    /// <param name="imageId">One of its pictures, or null for no cover.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public Task<Result> SetCoverAsync(Guid postId, Guid? imageId, CancellationToken cancellationToken) =>
        ChangeAsync(postId, AuditActions.PostPicturesChanged, "Changed the cover picture of the post {0}.", (post, now) => post.SetCover(imageId, now), cancellationToken);

    private static DateTime? Local(TimeZoneInfo zone, DateTimeOffset? utc) => utc is { } value ? LocalTimes.ToLocal(zone, value) : null;

    private static string? Validate(PostInput input) =>
        !Post.IsValidTitle(input.Title) ? $"Enter a title, up to {Post.MaxTitleLength} characters."
        : !Post.IsValidBody(input.Body) ? $"The text is at most {Post.MaxBodyLength:N0} characters."
        : null;

    /// <returns>The client's module settings when the signed-in owner may use posts.</returns>
    private async Task<Result<PostModule>> AccessAsync(CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } notOwner)
        {
            return Result.Failure<PostModule>(notOwner);
        }

        return await store.GetModuleAsync(cancellationToken) is { IsEnabled: true } module ? Result.Of(module) : Result.Failure<PostModule>(ModuleOff);
    }

    private async Task<PostStorage> StorageAsync(PostModule module, CancellationToken cancellationToken) =>
        new(await store.ImageBytesAsync(cancellationToken), settings.StorageBytesFor(module));

    /// <summary>Checks access, applies the change to the stored post, and records it once saved.</summary>
    /// <param name="postId">The post.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="summaryFormat">The audit summary, with <c>{0}</c> for the post's title.</param>
    /// <param name="change">Receives the post and the current time.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    private async Task<Result> ChangeAsync(Guid postId, string action, string summaryFormat, Func<Post, DateTimeOffset, Result> change, CancellationToken cancellationToken)
    {
        if (await CheckAccessAsync(cancellationToken) is { } denied)
        {
            return Result.Failure(denied);
        }

        string? title = null;
        var now = timeProvider.GetUtcNow();
        var result = await store.UpdateAsync(postId, post =>
        {
            var changed = change(post, now);
            title = post.Title;
            return changed;
        }, cancellationToken);

        if (result.Succeeded)
        {
            await RecordAsync(action, string.Format(CultureInfo.InvariantCulture, summaryFormat, title), postId, cancellationToken);
        }

        return result;
    }

    private Task RecordAsync(string action, string summary, Guid postId, CancellationToken cancellationToken) =>
        audit.RecordAsync(clientContext.ClientId, action, summary, postId, cancellationToken);

    private async Task<string> SaveFileAsync(Guid clientId, byte[] content, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content, writable: false);
        return await files.SaveAsync(clientId, Folder, FileTypes.Jpeg.Extension, stream, cancellationToken);
    }

    private async Task DeleteFilesAsync(IEnumerable<PostImage> removed, CancellationToken cancellationToken)
    {
        foreach (var image in removed)
        {
            await files.DeleteAsync(image.FileKey, cancellationToken);
            await files.DeleteAsync(image.ThumbnailKey, cancellationToken);
        }
    }
}
