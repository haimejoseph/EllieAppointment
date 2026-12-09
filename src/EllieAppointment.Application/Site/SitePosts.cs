using EllieAppointment.Application.Files;
using EllieAppointment.Application.Posts;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Application.Site;

/// <param name="Id">The picture.</param>
/// <param name="AltText">Its description; empty when the owner gave none.</param>
public sealed record SitePostImage(Guid Id, string AltText);

/// <param name="Id">The post.</param>
/// <param name="Title">Its title.</param>
/// <param name="Slug">Its address, <c>/posts/{slug}</c>.</param>
/// <param name="PublishedOn">The day it was first published, in the client's time zone; null for a draft.</param>
/// <param name="Excerpt">The start of its text, without formatting.</param>
/// <param name="Cover">Its cover picture, or null.</param>
public sealed record SitePostSummary(Guid Id, string Title, string Slug, DateOnly? PublishedOn, string Excerpt, SitePostImage? Cover);

/// <param name="Id">The post.</param>
/// <param name="Title">Its title.</param>
/// <param name="Slug">Its address.</param>
/// <param name="PublishedOn">The day it was first published, in the client's time zone; null for a draft.</param>
/// <param name="Blocks">Its text, read by <see cref="PostText"/>.</param>
/// <param name="Description">A short plain description for search engines and shared links.</param>
/// <param name="Cover">Its cover picture, or null.</param>
/// <param name="Gallery">Its other pictures, in order.</param>
/// <param name="UpdatedUtc">When it last changed.</param>
public sealed record SitePost(
    Guid Id,
    string Title,
    string Slug,
    DateOnly? PublishedOn,
    IReadOnlyList<PostBlock> Blocks,
    string Description,
    SitePostImage? Cover,
    IReadOnlyList<SitePostImage> Gallery,
    DateTimeOffset UpdatedUtc);

/// <param name="Posts">The page's posts, newest first.</param>
/// <param name="Page">From 1.</param>
/// <param name="PageCount">At least 1.</param>
public sealed record SitePostPage(IReadOnlyList<SitePostSummary> Posts, int Page, int PageCount);

/// <summary>
/// The current client's published posts for the public site. Everything here answers as if there were no posts
/// while the client's Posts module is off, so the pages and pictures return 404. Drafts never appear.
/// </summary>
public sealed class SitePosts(IPostStore store, IFileStorage files)
{
    public const int PageSize = 9;
    public const int ExcerptLength = 160;
    public const int MaxSitemapPosts = 1000;

    /// <param name="page">From 1.</param>
    /// <param name="timeZone">The client's time zone, for the dates.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or null when the module is off or there is no such page.</returns>
    public async Task<SitePostPage?> ListAsync(int page, string timeZone, CancellationToken cancellationToken)
    {
        if (page < 1 || !await IsOnAsync(cancellationToken))
        {
            return null;
        }

        var published = await store.ListPublishedAsync((page - 1) * PageSize, PageSize, cancellationToken);
        var pageCount = Math.Max(1, (published.Total + PageSize - 1) / PageSize);
        return page > pageCount ? null : new SitePostPage(published.Posts.Select(post => Summarize(post, timeZone)).ToList(), page, pageCount);
    }

    /// <returns>The published post, or null when the module is off or there is no such post.</returns>
    public async Task<SitePost?> FindAsync(string slug, string timeZone, CancellationToken cancellationToken) =>
        await IsOnAsync(cancellationToken) && await store.FindPublishedAsync(slug, cancellationToken) is { } post ? ToSitePost(post, timeZone) : null;

    /// <returns>The newest published posts; none while the module is off.</returns>
    public async Task<IReadOnlyList<SitePostSummary>> LatestAsync(int count, string timeZone, CancellationToken cancellationToken) =>
        await IsOnAsync(cancellationToken)
            ? (await store.ListPublishedAsync(0, count, cancellationToken)).Posts.Select(post => Summarize(post, timeZone)).ToList()
            : [];

    /// <returns>The address and last change of each published post, newest first, for the sitemap; none while the module is off.</returns>
    public async Task<IReadOnlyList<(string Slug, DateTimeOffset UpdatedUtc)>> ForSitemapAsync(CancellationToken cancellationToken) =>
        await IsOnAsync(cancellationToken)
            ? (await store.ListPublishedAsync(0, MaxSitemapPosts, cancellationToken)).Posts.Select(post => (post.Slug, post.UpdatedUtc)).ToList()
            : [];

    /// <param name="imageId">The picture.</param>
    /// <param name="thumbnail">The thumbnail rather than the web size.</param>
    /// <param name="includeDrafts">Also pictures of drafts: only for the client's own admin area.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The JPEG, or null.</returns>
    public async Task<Stream?> OpenImageAsync(Guid imageId, bool thumbnail, bool includeDrafts, CancellationToken cancellationToken) =>
        await IsOnAsync(cancellationToken) && await store.FindImageKeyAsync(imageId, thumbnail, publishedOnly: !includeDrafts, cancellationToken) is { } key
            ? await files.OpenReadAsync(key, cancellationToken)
            : null;

    public static SitePostSummary Summarize(Post post, string timeZone) =>
        new(post.Id, post.Title, post.Slug, PublishedOn(post, timeZone), PostText.Excerpt(post.Body, ExcerptLength), Image(post.Cover));

    /// <summary>The post as the site shows it; also for the owner's preview of a draft.</summary>
    public static SitePost ToSitePost(Post post, string timeZone)
    {
        var excerpt = PostText.Excerpt(post.Body, ExcerptLength);
        return new SitePost(
            post.Id,
            post.Title,
            post.Slug,
            PublishedOn(post, timeZone),
            PostText.Parse(post.Body),
            excerpt.Length > 0 ? excerpt : post.Title,
            Image(post.Cover),
            post.Images.Where(image => image.Id != post.CoverImageId).Select(image => Image(image)!).ToList(),
            post.UpdatedUtc);
    }

    private async Task<bool> IsOnAsync(CancellationToken cancellationToken) => (await store.GetModuleAsync(cancellationToken))?.IsEnabled == true;

    private static DateOnly? PublishedOn(Post post, string timeZone) =>
        post.IsPublished && post.PublishedUtc is { } published ? Client.LocalDate(timeZone, published) : null;

    private static SitePostImage? Image(PostImage? image) => image is null ? null : new SitePostImage(image.Id, image.AltText ?? "");
}
