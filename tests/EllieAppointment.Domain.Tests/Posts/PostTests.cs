using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Domain.Tests.Posts;

public sealed class PostTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 9, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_post_is_a_draft_with_trimmed_text()
    {
        var post = new Post("  Summer promo ", "summer-promo", "Hello\r\n\r\n", _now);

        (post.Title, post.Slug, post.Body, post.Status, post.PublishedUtc).Should().Be(("Summer promo", "summer-promo", "Hello", PostStatus.Draft, (DateTimeOffset?)null));
        new Post("Pictures", "pictures", "  \n ", _now).Body.Should().BeNull();
    }

    [Fact]
    public void Titles_and_text_have_limits()
    {
        Post.IsValidTitle("").Should().BeFalse();
        Post.IsValidTitle(new string('a', Post.MaxTitleLength)).Should().BeTrue();
        Post.IsValidTitle(new string('a', Post.MaxTitleLength + 1)).Should().BeFalse();
        Post.IsValidBody(new string('a', Post.MaxBodyLength)).Should().BeTrue();
        Post.IsValidBody(new string('a', Post.MaxBodyLength + 1)).Should().BeFalse();
    }

    [Fact]
    public void Slugs_come_from_the_title_and_never_repeat()
    {
        Post.SlugFor("Summer Promo!", new HashSet<string>()).Should().Be("summer-promo");
        Post.SlugFor("Summer Promo", new HashSet<string> { "summer-promo", "summer-promo-2" }).Should().Be("summer-promo-3");
        Post.SlugFor("!!!", new HashSet<string>()).Should().Be(Post.FallbackSlug);

        var longSlug = Post.SlugFor(new string('a', 80), new HashSet<string> { new('a', 63) });
        longSlug.Should().HaveLength(63).And.EndWith("-2");
        Slugs.IsValid(longSlug).Should().BeTrue();
    }

    [Fact]
    public void Publishing_keeps_the_first_date_and_fixes_the_address()
    {
        var post = new Post("Promo", "promo", null, _now);

        post.Publish(_now.AddHours(1));
        post.Unpublish(_now.AddHours(2));
        post.Publish(_now.AddHours(3));

        post.IsPublished.Should().BeTrue();
        post.PublishedUtc.Should().Be(_now.AddHours(1));
        post.CanChangeSlug.Should().BeFalse();
        var act = () => post.ChangeSlug("other", _now);
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Every_change_moves_the_updated_time_forward_even_within_the_same_instant()
    {
        var post = new Post("Promo", "promo", null, _now);

        post.Edit("Promo 2", null, _now);
        var first = post.UpdatedUtc;
        post.Publish(_now);

        first.Should().BeAfter(_now);
        post.UpdatedUtc.Should().BeAfter(first);
    }

    [Fact]
    public void The_first_picture_becomes_the_cover_and_a_post_has_a_picture_limit()
    {
        var post = new Post("Promo", "promo", null, _now);
        post.AssignToClient(Guid.CreateVersion7());

        var first = post.AddImage("a", "a-thumb", 100, maxImages: 2, _now).Value!;
        var second = post.AddImage("b", "b-thumb", 50, maxImages: 2, _now).Value!;
        var third = post.AddImage("c", "c-thumb", 10, maxImages: 2, _now);

        post.CoverImageId.Should().Be(first.Id);
        post.Images.Should().Equal(first, second);
        post.ImageBytes.Should().Be(150);
        first.ClientId.Should().Be(post.ClientId);
        first.PostId.Should().Be(post.Id);
        third.Error.Should().Contain("at most 2 pictures");
    }

    [Fact]
    public void Pictures_move_get_descriptions_and_can_be_the_cover()
    {
        var post = new Post("Promo", "promo", null, _now);
        var first = post.AddImage("a", "a-thumb", 1, 10, _now).Value!;
        var second = post.AddImage("b", "b-thumb", 1, 10, _now).Value!;

        post.MoveImage(second.Id, -1, _now).Succeeded.Should().BeTrue();
        post.MoveImage(second.Id, -1, _now).Succeeded.Should().BeTrue("the first picture stays first");
        post.SetAltText(first.Id, "  The salon  ", _now).Succeeded.Should().BeTrue();
        post.SetCover(second.Id, _now).Succeeded.Should().BeTrue();

        post.Images.Should().Equal(second, first);
        first.AltText.Should().Be("The salon");
        post.Cover.Should().Be(second);
        post.SetAltText(first.Id, new string('a', PostImage.MaxAltTextLength + 1), _now).Succeeded.Should().BeFalse();
        post.SetCover(Guid.NewGuid(), _now).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void Removing_the_cover_leaves_the_post_without_one()
    {
        var post = new Post("Promo", "promo", null, _now);
        var first = post.AddImage("a", "a-thumb", 1, 10, _now).Value!;
        post.AddImage("b", "b-thumb", 1, 10, _now);

        post.RemoveImage(first.Id, _now).Should().Be(first);

        post.CoverImageId.Should().BeNull();
        post.Images.Should().ContainSingle();
        post.RemoveImage(first.Id, _now).Should().BeNull();
    }
}
