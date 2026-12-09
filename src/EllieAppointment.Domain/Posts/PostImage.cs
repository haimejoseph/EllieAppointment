namespace EllieAppointment.Domain.Posts;

/// <summary>
/// A picture of a post, stored twice under <c>{clientId}/posts/</c>: a web size for the post page and a thumbnail
/// for lists. The files never change; a new picture is a new image with new files.
/// </summary>
public sealed class PostImage : ClientOwnedEntity
{
    public const int MaxAltTextLength = 200;

    internal PostImage(Guid postId, string fileKey, string thumbnailKey, long sizeBytes, string? altText, int sortOrder, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        PostId = postId;
        FileKey = fileKey;
        ThumbnailKey = thumbnailKey;
        SizeBytes = sizeBytes;
        SetAltText(altText);
        SortOrder = sortOrder;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private PostImage()
    {
    }

    public Guid Id { get; private set; }

    public Guid PostId { get; private set; }

    /// <summary>The <c>IFileStorage</c> key of the web size.</summary>
    public string FileKey { get; private set; } = null!;

    /// <summary>The <c>IFileStorage</c> key of the thumbnail.</summary>
    public string ThumbnailKey { get; private set; } = null!;

    /// <summary>Both stored files together, counted against the client's storage limit.</summary>
    public long SizeBytes { get; private set; }

    /// <summary>Describes the picture for people who cannot see it; plain text.</summary>
    public string? AltText { get; private set; }

    public int SortOrder { get; internal set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public static bool IsValidAltText(string? altText) => altText is null || altText.Trim().Length <= MaxAltTextLength;

    internal void SetAltText(string? altText)
    {
        if (!IsValidAltText(altText))
        {
            throw new ArgumentException($"A picture description is at most {MaxAltTextLength} characters.", nameof(altText));
        }

        AltText = string.IsNullOrWhiteSpace(altText) ? null : altText.Trim();
    }
}
