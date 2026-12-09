using EllieAppointment.Application.Posts;
using EllieAppointment.Domain.Posts;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Posts;

/// <summary>
/// Isolation tests for <see cref="Post"/> and <see cref="PostImage"/>: the query filters, row-level security, and the
/// client-carrying foreign key that stops a picture from joining another client's post.
/// </summary>
public sealed class PostIsolationTests(PostgresFixture postgres)
{
    private static readonly string[] _tables = ["posts", "post_images"];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_sees_only_its_own_posts_and_pictures()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var postA = await AddPostAsync(data, clientA.Id, "A news", published: false);
        var postB = await AddPostAsync(data, clientB.Id, "B news", published: true);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Posts.Select(post => post.Id).ToListAsync(_cancellationToken)).Should().Equal(postA.Id);
        (await context.PostImages.Select(image => image.PostId).ToListAsync(_cancellationToken)).Should().Equal(postA.Id);
        (await context.Posts.IgnoreQueryFilters().Select(post => post.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<Guid>(context, $"SELECT DISTINCT client_id FROM {table}", _cancellationToken)).Should().Equal([clientA.Id], table);
        }

        var store = data.ForClient<IPostStore>(clientA.Id);
        (await store.FindAsync(postB.Id, _cancellationToken)).Should().BeNull();
        (await store.ListAsync(_cancellationToken)).Select(post => post.Id).Should().Equal(postA.Id);
        (await store.FindImageKeyAsync(postB.Images[0].Id, thumbnail: false, publishedOnly: false, _cancellationToken)).Should().BeNull();
        (await store.ImageBytesAsync(_cancellationToken)).Should().Be(300);
    }

    [Fact]
    public async Task Without_a_client_nothing_is_visible()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await AddPostAsync(data, client.Id, "News", published: true);

        await using var context = await data.ForClientAsync(null, _cancellationToken);

        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<long>(context, $"SELECT count(*) FROM {table}", _cancellationToken)).Should().Equal([0L], table);
        }

        var store = data.ForClient<IPostStore>(null);
        (await store.GetModuleAsync(_cancellationToken)).Should().BeNull();
        (await store.ListPublishedAsync(0, 10, _cancellationToken)).Total.Should().Be(0);
    }

    [Fact]
    public async Task Rows_for_another_client_are_rejected_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var postB = await AddPostAsync(data, clientB.Id, "B news", published: true);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        var insert = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO posts (id, client_id, title, slug, status, created_utc, updated_utc) VALUES ({Guid.CreateVersion7()}, {clientB.Id}, 'Planted', 'planted', 'Published', {DataAccess.Now}, {DataAccess.Now})",
            _cancellationToken);

        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
        (await context.Database.ExecuteSqlAsync($"UPDATE posts SET title = 'Hacked' WHERE id = {postB.Id}", _cancellationToken)).Should().Be(0);
        (await context.Database.ExecuteSqlAsync($"DELETE FROM post_images WHERE post_id = {postB.Id}", _cancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task A_picture_cannot_join_another_clients_post_even_through_the_system_role()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var postB = await AddPostAsync(data, clientB.Id, "B news", published: true);
        await using var system = await data.SystemAsync(_cancellationToken);

        var insert = () => system.Database.ExecuteSqlAsync(
            $"INSERT INTO post_images (id, client_id, post_id, file_key, thumbnail_key, size_bytes, sort_order, created_utc) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {postB.Id}, 'a', 'b', 1, 1, {DataAccess.Now})",
            _cancellationToken);

        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
    }

    /// <summary>A post with one picture (300 bytes), saved through system access.</summary>
    internal static async Task<Post> AddPostAsync(DataAccess data, Guid clientId, string title, bool published)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var post = new Post(title, Post.SlugFor(title, new HashSet<string>()), "Some **news**.", DataAccess.Now);
        post.AssignToClient(clientId);
        post.AddImage($"{clientId}/posts/{Guid.NewGuid():N}.jpg", $"{clientId}/posts/{Guid.NewGuid():N}.jpg", 300, 10, DataAccess.Now);
        if (published)
        {
            post.Publish(DataAccess.Now);
        }

        await using var system = await data.SystemAsync(cancellationToken);
        system.Posts.Add(post);
        await system.SaveChangesAsync(cancellationToken);
        return post;
    }
}
