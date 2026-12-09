using EllieAppointment.Application.Files;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.Posts;
using EllieAppointment.Domain.Posts;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>Posts saved straight through the stores, for page tests.</summary>
internal static class TestPosts
{
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xDB, 1, 2, 3];

    public static async Task SwitchAsync(WebAppFactory app, Guid clientId, bool on, CancellationToken cancellationToken)
    {
        await using var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(cancellationToken);
        var client = await context.Clients.SingleAsync(candidate => candidate.Id == clientId, cancellationToken);
        client.SetPostsModule(on, null);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Saves a post through the client's own data access, with one stored picture when asked.</summary>
    public static async Task<Post> AddAsync(
        WebAppFactory app, Guid clientId, string title, string body, bool published, CancellationToken cancellationToken, bool withPicture = false)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        var store = scope.ServiceProvider.GetRequiredService<IPostStore>();
        var now = DateTimeOffset.UtcNow;
        var post = new Post(title, Post.SlugFor(title, await store.SlugsAsync(cancellationToken)), body, now);
        if (withPicture)
        {
            var files = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            using var web = new MemoryStream(Jpeg);
            using var thumbnail = new MemoryStream(Jpeg);
            post.AddImage(
                await files.SaveAsync(clientId, "posts", ".jpg", web, cancellationToken),
                await files.SaveAsync(clientId, "posts", ".jpg", thumbnail, cancellationToken),
                Jpeg.Length * 2,
                10,
                now);
        }

        if (published)
        {
            post.Publish(now);
        }

        (await store.AddAsync(post, cancellationToken)).Succeeded.Should().BeTrue();
        return post;
    }
}
