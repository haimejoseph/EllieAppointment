using EllieAppointment.Application.Posts;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Posts;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Posts;

public sealed class PostStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pictures_are_added_moved_and_removed_with_the_post()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<IPostStore>(client.Id);
        var post = new Post("Promo", "promo", null, DataAccess.Now);
        (await store.AddAsync(post, _cancellationToken)).Succeeded.Should().BeTrue();

        Guid second = default;
        (await store.UpdateAsync(post.Id, changed =>
        {
            changed.AddImage("a", "a-thumb", 10, 10, DataAccess.Now);
            second = changed.AddImage("b", "b-thumb", 20, 10, DataAccess.Now).Value!.Id;
            return changed.MoveImage(second, -1, DataAccess.Now);
        }, _cancellationToken)).Succeeded.Should().BeTrue();

        var saved = (await store.FindAsync(post.Id, _cancellationToken))!;
        saved.Images.Select(image => image.FileKey).Should().Equal("b", "a");
        saved.Images.Should().OnlyContain(image => image.ClientId == client.Id);
        (await store.ImageBytesAsync(_cancellationToken)).Should().Be(30);

        (await store.UpdateAsync(post.Id, changed => changed.RemoveImage(second, DataAccess.Now) is null ? Result.Failure("missing") : Result.Success, _cancellationToken))
            .Succeeded.Should().BeTrue();
        (await store.FindAsync(post.Id, _cancellationToken))!.Images.Select(image => image.FileKey).Should().Equal("a");

        var deleted = await store.DeleteAsync(post.Id, _cancellationToken);
        deleted!.Images.Should().ContainSingle();
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        (await context.PostImages.AnyAsync(_cancellationToken)).Should().BeFalse("pictures go with their post");
    }

    [Fact]
    public async Task A_save_based_on_an_older_copy_is_refused()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<IPostStore>(client.Id);
        var post = new Post("Promo", "promo", null, DataAccess.Now);
        await store.AddAsync(post, _cancellationToken);

        var loaded = new TaskCompletionSource();
        var gate = new TaskCompletionSource();
        var slow = Task.Run(() => store.UpdateAsync(post.Id, changed =>
        {
            changed.Edit("Slow", null, DataAccess.Now);

            // Both changes start from the same copy; the other one saves first.
            loaded.SetResult();
            gate.Task.Wait(_cancellationToken);
            return Result.Success;
        }, _cancellationToken), _cancellationToken);
        await loaded.Task;
        var fast = await data.ForClient<IPostStore>(client.Id).UpdateAsync(post.Id, changed =>
        {
            changed.Edit("Fast", null, DataAccess.Now);
            return Result.Success;
        }, _cancellationToken);
        gate.SetResult();

        fast.Succeeded.Should().BeTrue();
        (await slow).Error.Should().Be(PostMessages.ChangedElsewhere);
        (await store.FindAsync(post.Id, _cancellationToken))!.Title.Should().Be("Fast");
    }

    [Fact]
    public async Task Two_posts_cannot_share_an_address()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.ForClient<IPostStore>(client.Id);

        (await store.AddAsync(new Post("Promo", "promo", null, DataAccess.Now), _cancellationToken)).Succeeded.Should().BeTrue();
        (await store.AddAsync(new Post("Promo", "promo", null, DataAccess.Now), _cancellationToken)).Error.Should().Contain("took this address");
        (await store.SlugsAsync(_cancellationToken)).Should().BeEquivalentTo(["promo"]);
    }

    [Fact]
    public async Task The_public_queries_see_only_published_posts()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var draft = await PostIsolationTests.AddPostAsync(data, client.Id, "Draft news", published: false);
        var published = await PostIsolationTests.AddPostAsync(data, client.Id, "Published news", published: true);
        var store = data.ForClient<IPostStore>(client.Id);

        var page = await store.ListPublishedAsync(0, 10, _cancellationToken);
        page.Total.Should().Be(1);
        page.Posts.Should().ContainSingle().Which.Images.Should().ContainSingle();
        (await store.FindPublishedAsync(published.Slug, _cancellationToken)).Should().NotBeNull();
        (await store.FindPublishedAsync(draft.Slug, _cancellationToken)).Should().BeNull();
        (await store.FindImageKeyAsync(draft.Images[0].Id, thumbnail: false, publishedOnly: true, _cancellationToken)).Should().BeNull();
        (await store.FindImageKeyAsync(draft.Images[0].Id, thumbnail: true, publishedOnly: false, _cancellationToken)).Should().Be(draft.Images[0].ThumbnailKey);
        (await store.FindImageKeyAsync(published.Images[0].Id, thumbnail: false, publishedOnly: true, _cancellationToken)).Should().Be(published.Images[0].FileKey);
    }

    [Fact]
    public async Task The_module_settings_come_from_the_clients_own_row()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            var saved = await system.Clients.SingleAsync(candidate => candidate.Id == client.Id, _cancellationToken);
            saved.SetPostsModule(true, 50);
            await system.SaveChangesAsync(_cancellationToken);
        }

        (await data.ForClient<IPostStore>(client.Id).GetModuleAsync(_cancellationToken)).Should().Be(new PostModule(true, 50));
    }
}
