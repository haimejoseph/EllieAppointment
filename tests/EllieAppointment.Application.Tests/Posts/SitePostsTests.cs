using EllieAppointment.Application.Posts;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Application.Tests.Posts;

public sealed class SitePostsTests
{
    private static readonly Guid _clientId = Guid.CreateVersion7();
    private static readonly DateTimeOffset _now = new(2026, 12, 9, 20, 0, 0, TimeSpan.Zero);

    private readonly FakePostStore _store = new(_clientId);
    private readonly FakeFileStorage _files = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_published_posts_appear_with_dates_in_the_clients_time_zone()
    {
        Add("Draft", published: false);
        Add("Published", published: true);

        var page = (await Posts().ListAsync(1, "Asia/Manila", _cancellationToken))!;

        page.Posts.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Title = "Published",
            Slug = "published",
            PublishedOn = (DateOnly?)new DateOnly(2026, 12, 10),
            Excerpt = "Big news.",
        });
        (await Posts().FindAsync("draft", "Asia/Manila", _cancellationToken)).Should().BeNull();
        (await Posts().FindAsync("published", "Asia/Manila", _cancellationToken))!.Blocks.Should().ContainSingle();
    }

    [Fact]
    public async Task Posts_come_in_pages_of_nine_and_a_page_past_the_end_is_not_found()
    {
        for (var count = 0; count < 10; count++)
        {
            Add($"Post {count}", published: true);
        }

        var first = (await Posts().ListAsync(1, "UTC", _cancellationToken))!;
        var second = (await Posts().ListAsync(2, "UTC", _cancellationToken))!;

        (first.Posts.Count, first.PageCount, second.Posts.Count, second.Page).Should().Be((9, 2, 1, 2));
        (await Posts().ListAsync(3, "UTC", _cancellationToken)).Should().BeNull();
        (await Posts().ListAsync(0, "UTC", _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task With_the_module_off_the_site_has_no_posts_and_no_pictures()
    {
        var post = Add("Published", published: true);
        var image = post.Images[0];
        _store.Module = new PostModule(false, null);

        (await Posts().ListAsync(1, "UTC", _cancellationToken)).Should().BeNull();
        (await Posts().FindAsync("published", "UTC", _cancellationToken)).Should().BeNull();
        (await Posts().LatestAsync(3, "UTC", _cancellationToken)).Should().BeEmpty();
        (await Posts().ForSitemapAsync(_cancellationToken)).Should().BeEmpty();
        (await Posts().OpenImageAsync(image.Id, thumbnail: false, includeDrafts: true, _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task A_drafts_pictures_are_shown_only_to_the_admin_area()
    {
        var draft = Add("Draft", published: false);
        var image = draft.Images[0];

        (await Posts().OpenImageAsync(image.Id, thumbnail: true, includeDrafts: false, _cancellationToken)).Should().BeNull();
        (await Posts().OpenImageAsync(image.Id, thumbnail: true, includeDrafts: true, _cancellationToken)).Should().NotBeNull();
    }

    [Fact]
    public void The_cover_leads_and_the_other_pictures_follow_in_order()
    {
        var post = new Post("Promo", "promo", "", _now);
        var cover = post.AddImage("a", "a-thumb", 1, 10, _now).Value!;
        var second = post.AddImage("b", "b-thumb", 1, 10, _now).Value!;
        post.SetAltText(second.Id, "Chairs", _now);

        var site = SitePosts.ToSitePost(post, "UTC");

        site.Cover.Should().Be(new SitePostImage(cover.Id, ""));
        site.Gallery.Should().Equal(new SitePostImage(second.Id, "Chairs"));
        site.Description.Should().Be("Promo", "a post without text is described by its title");
        site.PublishedOn.Should().BeNull("drafts have no date");
    }

    private SitePosts Posts() => new(_store, _files);

    private Post Add(string title, bool published)
    {
        var post = new Post(title, Post.SlugFor(title, _store.Posts.Select(existing => existing.Slug).ToHashSet()), "Big **news**.", _now);
        post.AssignToClient(_clientId);
        var key = $"{_clientId}/posts/{Guid.NewGuid():N}.jpg";
        _files.Stored[key] = [1];
        post.AddImage(key, key, 1, 10, _now);
        if (published)
        {
            post.Publish(_now);
        }

        _store.Posts.Add(post);
        return post;
    }
}
