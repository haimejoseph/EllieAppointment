using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Application.Posts;

/// <summary>
/// The current client's posts and their pictures, through the client's own data access (query filters and
/// row-level security), so another client's posts are never read or changed. Posts are returned with their pictures.
/// </summary>
public interface IPostStore
{
    /// <returns>The client's Posts module settings, or null without a current client.</returns>
    Task<PostModule?> GetModuleAsync(CancellationToken cancellationToken);

    /// <returns>Every post, drafts too, newest first; read-only.</returns>
    Task<IReadOnlyList<Post>> ListAsync(CancellationToken cancellationToken);

    /// <returns>The post, a draft or not, read-only; or null.</returns>
    Task<Post?> FindAsync(Guid postId, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> SlugsAsync(CancellationToken cancellationToken);

    /// <returns>The space all of the client's post pictures use, in bytes.</returns>
    Task<long> ImageBytesAsync(CancellationToken cancellationToken);

    /// <returns>A failure when another post took the slug in the meantime.</returns>
    Task<Result> AddAsync(Post post, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the post, applies <paramref name="change"/>, and saves only if it succeeded and nobody saved the post since
    /// it was loaded.
    /// </summary>
    Task<Result> UpdateAsync(Guid postId, Func<Post, Result> change, CancellationToken cancellationToken);

    /// <returns>The deleted post with its pictures, whose files the caller deletes; or null when there is no such post.</returns>
    Task<Post?> DeleteAsync(Guid postId, CancellationToken cancellationToken);

    /// <returns>A page of published posts, newest first, and how many there are in all.</returns>
    Task<PublishedPosts> ListPublishedAsync(int skip, int take, CancellationToken cancellationToken);

    /// <returns>The published post with this slug, or null.</returns>
    Task<Post?> FindPublishedAsync(string slug, CancellationToken cancellationToken);

    /// <param name="imageId">The picture.</param>
    /// <param name="thumbnail">The thumbnail rather than the web size.</param>
    /// <param name="publishedOnly">Only a picture of a published post (the public site).</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The storage key, or null.</returns>
    Task<string?> FindImageKeyAsync(Guid imageId, bool thumbnail, bool publishedOnly, CancellationToken cancellationToken);
}

/// <param name="IsEnabled">The super-admin switched the module on for this client.</param>
/// <param name="StorageMegabytes">The client's own limit on picture space, or null for the default.</param>
/// <param name="TimeZone">The client's time zone, for showing dates.</param>
public sealed record PostModule(bool IsEnabled, int? StorageMegabytes, string TimeZone = Client.DefaultTimeZone);

public sealed record PublishedPosts(IReadOnlyList<Post> Posts, int Total);
