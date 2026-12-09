using EllieAppointment.Application.Posts;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Application.Tests.Posts;

/// <summary>One client's posts in memory. Changes apply to the stored posts directly.</summary>
internal sealed class FakePostStore(Guid clientId) : IPostStore
{
    public PostModule? Module { get; set; } = new(true, null);

    public List<Post> Posts { get; } = [];

    /// <summary>Set to make every update fail after the change ran, as a lost race would.</summary>
    public string? UpdateFailure { get; set; }

    public Task<PostModule?> GetModuleAsync(CancellationToken cancellationToken) => Task.FromResult(Module);

    public Task<IReadOnlyList<Post>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Post>>(Posts.ToList());

    public Task<Post?> FindAsync(Guid postId, CancellationToken cancellationToken) => Task.FromResult(Posts.SingleOrDefault(post => post.Id == postId));

    public Task<IReadOnlySet<string>> SlugsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlySet<string>>(Posts.Select(post => post.Slug).ToHashSet());

    public Task<long> ImageBytesAsync(CancellationToken cancellationToken) => Task.FromResult(Posts.Sum(post => post.ImageBytes));

    public Task<Result> AddAsync(Post post, CancellationToken cancellationToken)
    {
        post.AssignToClient(clientId);
        Posts.Add(post);
        return Task.FromResult(Result.Success);
    }

    public Task<Result> UpdateAsync(Guid postId, Func<Post, Result> change, CancellationToken cancellationToken)
    {
        if (Posts.SingleOrDefault(post => post.Id == postId) is not { } post)
        {
            return Task.FromResult(Result.Failure(PostMessages.NotFound));
        }

        var result = change(post);
        return Task.FromResult(result.Succeeded && UpdateFailure is { } failure ? Result.Failure(failure) : result);
    }

    public Task<Post?> DeleteAsync(Guid postId, CancellationToken cancellationToken)
    {
        var post = Posts.SingleOrDefault(candidate => candidate.Id == postId);
        if (post is not null)
        {
            Posts.Remove(post);
        }

        return Task.FromResult(post);
    }

    public Task<PublishedPosts> ListPublishedAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var published = Posts.Where(post => post.IsPublished).OrderByDescending(post => post.PublishedUtc).ToList();
        return Task.FromResult(new PublishedPosts(published.Skip(skip).Take(take).ToList(), published.Count));
    }

    public Task<Post?> FindPublishedAsync(string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Posts.SingleOrDefault(post => post.Slug == slug && post.IsPublished));

    public Task<string?> FindImageKeyAsync(Guid imageId, bool thumbnail, bool publishedOnly, CancellationToken cancellationToken) =>
        Task.FromResult(Posts
            .Where(post => !publishedOnly || post.IsPublished)
            .SelectMany(post => post.Images)
            .Where(image => image.Id == imageId)
            .Select(image => thumbnail ? image.ThumbnailKey : image.FileKey)
            .SingleOrDefault());
}
