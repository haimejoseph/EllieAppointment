using EllieAppointment.Application.Posts;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Posts;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Posts;

/// <summary>One client's data access; a new context per call, because interactive screens live long.</summary>
internal sealed class PostStore(IDbContextFactory<AppDbContext> dbContextFactory) : IPostStore
{
    public async Task<PostModule?> GetModuleAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Clients
            .Select(client => new PostModule(client.PostsEnabled, client.PostStorageMegabytes, client.TimeZone))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Post>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Posts.AsNoTracking().Include(post => post.Images)
            .OrderByDescending(post => post.Status == PostStatus.Draft).ThenByDescending(post => post.PublishedUtc).ThenByDescending(post => post.CreatedUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<Post?> FindAsync(Guid postId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Posts.AsNoTracking().Include(post => post.Images).SingleOrDefaultAsync(post => post.Id == postId, cancellationToken);
    }

    public async Task<IReadOnlySet<string>> SlugsAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return (await context.Posts.Select(post => post.Slug).ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<long> ImageBytesAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.PostImages.SumAsync(image => image.SizeBytes, cancellationToken);
    }

    public async Task<Result> AddAsync(Post post, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        context.Posts.Add(post);
        return await SaveAsync(context, cancellationToken);
    }

    public async Task<Result> UpdateAsync(Guid postId, Func<Post, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Posts.Include(post => post.Images).SingleOrDefaultAsync(post => post.Id == postId, cancellationToken) is not { } post)
        {
            return Result.Failure(PostMessages.NotFound);
        }

        var result = change(post);
        return result.Succeeded ? await SaveAsync(context, cancellationToken) : result;
    }

    public async Task<Post?> DeleteAsync(Guid postId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Posts.Include(post => post.Images).SingleOrDefaultAsync(post => post.Id == postId, cancellationToken) is not { } post)
        {
            return null;
        }

        context.Posts.Remove(post);
        await context.SaveChangesAsync(cancellationToken);
        return post;
    }

    public async Task<PublishedPosts> ListPublishedAsync(int skip, int take, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var published = context.Posts.AsNoTracking().Where(post => post.Status == PostStatus.Published);
        var total = await published.CountAsync(cancellationToken);
        var posts = await published.Include(post => post.Images)
            .OrderByDescending(post => post.PublishedUtc).ThenByDescending(post => post.Id)
            .Skip(skip).Take(take)
            .ToListAsync(cancellationToken);
        return new PublishedPosts(posts, total);
    }

    public async Task<Post?> FindPublishedAsync(string slug, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Posts.AsNoTracking().Include(post => post.Images)
            .SingleOrDefaultAsync(post => post.Slug == slug && post.Status == PostStatus.Published, cancellationToken);
    }

    public async Task<string?> FindImageKeyAsync(Guid imageId, bool thumbnail, bool publishedOnly, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.PostImages
            .Where(image => image.Id == imageId)
            .Where(image => !publishedOnly || context.Posts.Any(post => post.Id == image.PostId && post.Status == PostStatus.Published))
            .Select(image => thumbnail ? image.ThumbnailKey : image.FileKey)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private static async Task<Result> SaveAsync(AppDbContext context, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(PostMessages.ChangedElsewhere);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure("Another post took this address at the same time. Save again.");
        }
    }
}
