namespace EllieAppointment.Domain.Posts;

/// <summary>
/// A client's post (news, an offer, a notice) with its pictures. The text uses the small format of
/// <see cref="PostText"/> and is never treated as HTML. Every change sets <see cref="UpdatedUtc"/>, which the database
/// uses to refuse a save based on an older copy, so two open editors cannot silently overwrite each other.
/// </summary>
public sealed class Post : ClientOwnedEntity
{
    public const int MaxTitleLength = 150;
    public const int MaxBodyLength = 20_000;
    public const string FallbackSlug = "post";

    private const int SlugLength = 63;

    private readonly List<PostImage> _images = [];

    public Post(string title, string slug, string? body, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        SetTitle(title);
        Slug = Slugs.EnsureValid(slug, nameof(slug));
        SetBody(body);
        Status = PostStatus.Draft;
        CreatedUtc = createdUtc.ToUniversalTime();
        UpdatedUtc = CreatedUtc;
    }

    private Post()
    {
    }

    public Guid Id { get; private set; }

    public string Title { get; private set; } = null!;

    /// <summary>The post's address on the site, <c>/posts/{slug}</c>; unique within the client.</summary>
    public string Slug { get; private set; } = null!;

    /// <summary>In the format of <see cref="PostText"/>, or null for a post with only pictures.</summary>
    public string? Body { get; private set; }

    public PostStatus Status { get; private set; }

    /// <summary>When the post was first published; kept when it is unpublished and published again.</summary>
    public DateTimeOffset? PublishedUtc { get; private set; }

    /// <summary>One of the post's pictures, shown above the text, in lists, and when the post is shared; or none.</summary>
    public Guid? CoverImageId { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public DateTimeOffset UpdatedUtc { get; private set; }

    public IReadOnlyList<PostImage> Images => _images.OrderBy(image => image.SortOrder).ToList();

    public PostImage? Cover => _images.SingleOrDefault(image => image.Id == CoverImageId);

    public bool IsPublished => Status == PostStatus.Published;

    /// <summary>Once published, the address stays, so links people shared keep working.</summary>
    public bool CanChangeSlug => PublishedUtc is null;

    public long ImageBytes => _images.Sum(image => image.SizeBytes);

    public static bool IsValidTitle(string? title) => !string.IsNullOrWhiteSpace(title) && title.Trim().Length <= MaxTitleLength;

    public static bool IsValidBody(string? body) => body is null || PostText.Normalize(body).Length <= MaxBodyLength;

    /// <summary>
    /// A slug from the title that none of <paramref name="taken"/> uses: "Summer promo" becomes <c>summer-promo</c>,
    /// then <c>summer-promo-2</c>, and so on. A title without letters or digits gives <see cref="FallbackSlug"/>.
    /// </summary>
    public static string SlugFor(string title, IReadOnlySet<string> taken)
    {
        var baseSlug = Slugs.FromName(title) is { Length: > 0 } fromTitle ? fromTitle : FallbackSlug;
        if (!taken.Contains(baseSlug))
        {
            return baseSlug;
        }

        var number = 2;
        string candidate;
        do
        {
            var suffix = $"-{number++}";
            var stem = baseSlug.Length + suffix.Length > SlugLength ? baseSlug[..(SlugLength - suffix.Length)].TrimEnd('-') : baseSlug;
            candidate = stem + suffix;
        }
        while (taken.Contains(candidate));

        return candidate;
    }

    public void Edit(string title, string? body, DateTimeOffset now)
    {
        SetTitle(title);
        SetBody(body);
        Touch(now);
    }

    public void ChangeSlug(string slug, DateTimeOffset now)
    {
        if (!CanChangeSlug)
        {
            throw new InvalidOperationException("A post that was published keeps its address.");
        }

        Slug = Slugs.EnsureValid(slug, nameof(slug));
        Touch(now);
    }

    public void Publish(DateTimeOffset now)
    {
        Status = PostStatus.Published;
        PublishedUtc ??= now.ToUniversalTime();
        Touch(now);
    }

    public void Unpublish(DateTimeOffset now)
    {
        Status = PostStatus.Draft;
        Touch(now);
    }

    /// <summary>Adds a stored picture at the end; the first picture of a post without a cover becomes its cover.</summary>
    /// <param name="fileKey">The stored web size.</param>
    /// <param name="thumbnailKey">The stored thumbnail.</param>
    /// <param name="sizeBytes">Both files together.</param>
    /// <param name="maxImages">How many pictures a post may have.</param>
    /// <param name="now">The current time.</param>
    public Result<PostImage> AddImage(string fileKey, string thumbnailKey, long sizeBytes, int maxImages, DateTimeOffset now)
    {
        if (_images.Count >= maxImages)
        {
            return Result.Failure<PostImage>($"A post can have at most {maxImages} pictures. Remove one before adding another.");
        }

        var image = new PostImage(Id, fileKey, thumbnailKey, sizeBytes, altText: null, (_images.Count == 0 ? 0 : _images.Max(existing => existing.SortOrder)) + 1, now);
        if (ClientId != Guid.Empty)
        {
            image.AssignToClient(ClientId);
        }

        _images.Add(image);
        CoverImageId ??= image.Id;
        Touch(now);
        return Result.Of(image);
    }

    /// <returns>The removed picture, whose files the caller deletes once the change is saved; or null when it is not this post's.</returns>
    public PostImage? RemoveImage(Guid imageId, DateTimeOffset now)
    {
        if (Find(imageId) is not { } image)
        {
            return null;
        }

        _images.Remove(image);
        if (CoverImageId == imageId)
        {
            CoverImageId = null;
        }

        Touch(now);
        return image;
    }

    public Result SetAltText(Guid imageId, string? altText, DateTimeOffset now)
    {
        if (Find(imageId) is not { } image)
        {
            return Result.Failure(MissingImage);
        }

        if (!PostImage.IsValidAltText(altText))
        {
            return Result.Failure($"A picture description is at most {PostImage.MaxAltTextLength} characters.");
        }

        image.SetAltText(altText);
        Touch(now);
        return Result.Success;
    }

    /// <summary>Swaps the picture with its neighbor: earlier for a negative <paramref name="direction"/>, later otherwise.</summary>
    public Result MoveImage(Guid imageId, int direction, DateTimeOffset now)
    {
        var ordered = Images;
        var index = ordered.ToList().FindIndex(image => image.Id == imageId);
        if (index < 0)
        {
            return Result.Failure(MissingImage);
        }

        var neighbor = index + Math.Sign(direction);
        if (direction == 0 || neighbor < 0 || neighbor >= ordered.Count)
        {
            return Result.Success;
        }

        (ordered[index].SortOrder, ordered[neighbor].SortOrder) = (ordered[neighbor].SortOrder, ordered[index].SortOrder);
        Touch(now);
        return Result.Success;
    }

    /// <param name="imageId">One of the post's pictures, or null for no cover.</param>
    /// <param name="now">The current time.</param>
    public Result SetCover(Guid? imageId, DateTimeOffset now)
    {
        if (imageId is { } id && Find(id) is null)
        {
            return Result.Failure(MissingImage);
        }

        CoverImageId = imageId;
        Touch(now);
        return Result.Success;
    }

    private const string MissingImage = "That picture is no longer part of this post. Reload the page.";

    private PostImage? Find(Guid imageId) => _images.SingleOrDefault(image => image.Id == imageId);

    private void SetTitle(string title)
    {
        if (!IsValidTitle(title))
        {
            throw new ArgumentException($"A post title is required, up to {MaxTitleLength} characters.", nameof(title));
        }

        Title = title.Trim();
    }

    private void SetBody(string? body)
    {
        if (!IsValidBody(body))
        {
            throw new ArgumentException($"A post's text is at most {MaxBodyLength} characters.", nameof(body));
        }

        var normalized = body is null ? "" : PostText.Normalize(body);
        Body = normalized.Length > 0 ? normalized : null;
    }

    /// <summary>
    /// Always moves the time forward, by at least the database's precision (a microsecond), so every change is a
    /// change of this row and is checked against the copy it started from.
    /// </summary>
    private void Touch(DateTimeOffset now)
    {
        var next = now.ToUniversalTime();
        UpdatedUtc = next >= UpdatedUtc.AddMicroseconds(1) ? next : UpdatedUtc.AddMicroseconds(1);
    }
}
