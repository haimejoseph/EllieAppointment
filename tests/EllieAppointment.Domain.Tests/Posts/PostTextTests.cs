using EllieAppointment.Domain.Posts;

namespace EllieAppointment.Domain.Tests.Posts;

public sealed class PostTextTests
{
    [Fact]
    public void Blank_lines_separate_paragraphs_and_single_line_breaks_are_kept()
    {
        var blocks = PostText.Parse("Open on Sunday.\r\nFrom 9 to 5.\n\n\nSee you!");

        blocks.Should().HaveCount(2);
        Lines(blocks[0]).Should().Equal("Open on Sunday.", "From 9 to 5.");
        Lines(blocks[1]).Should().Equal("See you!");
    }

    [Fact]
    public void Headings_and_bullet_lists_are_recognized()
    {
        var blocks = PostText.Parse("## New services\n- Haircut\n* Manicure\nAsk us.");

        blocks[0].Should().BeOfType<PostHeading>().Which.Content.Should().Equal(Text("New services"));
        blocks[1].Should().BeOfType<PostBulletList>().Which.Items.Select(Joined).Should().Equal("Haircut", "Manicure");
        blocks[2].Should().BeOfType<PostParagraph>();
    }

    [Fact]
    public void Bold_italic_and_links_become_styled_runs()
    {
        var runs = Runs("A **big** sale, *today* only: [book here](https://bella.example/appointment).");

        runs.Should().Equal(
            Text("A "),
            new PostInline(PostInlineKind.Bold, "big"),
            Text(" sale, "),
            new PostInline(PostInlineKind.Italic, "today"),
            Text(" only: "),
            new PostInline(PostInlineKind.Link, "book here", "https://bella.example/appointment"),
            Text("."));
    }

    [Fact]
    public void A_bare_address_becomes_a_link_without_the_punctuation_after_it()
    {
        Runs("See https://bella.example/promo, or call.").Should().Equal(
            Text("See "),
            new PostInline(PostInlineKind.Link, "https://bella.example/promo", "https://bella.example/promo"),
            Text(", or call."));
    }

    [Theory]
    [InlineData("[click](javascript:alert(1))")]
    [InlineData("[click](data:text/html;base64,PHNjcmlwdD4=)")]
    [InlineData("[click](//evil.example)")]
    [InlineData("[click](file:///etc/passwd)")]
    [InlineData("[click](vbscript:msgbox)")]
    [InlineData("[click]( javascript:alert(1) )")]
    [InlineData("javascript:alert(1)")]
    public void Links_to_anything_but_http_or_https_stay_plain_text(string line)
    {
        Runs(line).Should().OnlyContain(run => run.Kind != PostInlineKind.Link);
    }

    [Theory]
    [InlineData("<script>alert('x')</script>")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("<a href=\"javascript:alert(1)\">hi</a>")]
    [InlineData("\"><iframe src=https://evil.example>")]
    public void Html_is_kept_as_text_never_as_markup(string line)
    {
        var runs = Runs(line);

        runs.Select(run => run.Text).Should().Contain(text => text.Contains('<'));
        string.Concat(runs.Select(run => run.Text)).Should().Contain("<");
        runs.Where(run => run.Kind == PostInlineKind.Link).Should().OnlyContain(run => run.Url!.StartsWith("https://"));
    }

    [Fact]
    public void Markers_that_do_not_pair_up_stay_as_typed()
    {
        Runs("2 * 3 = 6 and **not bold").Should().Equal(Text("2 * 3 = 6 and **not bold"));
        Runs("[no address]").Should().Equal(Text("[no address]"));
        Runs("** spaced **").Should().Equal(Text("** spaced **"));
    }

    [Fact]
    public void Bold_inside_a_line_with_single_stars_is_still_bold()
    {
        Runs("**Sale** today").Should().Equal(new PostInline(PostInlineKind.Bold, "Sale"), Text(" today"));
    }

    [Fact]
    public void Control_characters_are_removed_and_tabs_become_spaces()
    {
        PostText.Normalize("  \nOne\u0000\u0007\tTwo   \r\n\n").Should().Be("One Two");
    }

    [Fact]
    public void Plain_text_and_excerpts_leave_out_the_markers()
    {
        const string Body = "## Hello\n**Big** sale on *all* [cuts](https://bella.example).\n- one\n- two";

        PostText.PlainText(Body).Should().Be("Hello Big sale on all cuts. one two");
        PostText.Excerpt(Body, 20).Should().Be("Hello Big sale on…");
        PostText.Excerpt("Short", 20).Should().Be("Short");
        PostText.Excerpt(null, 20).Should().BeEmpty();
    }

    private static PostInline Text(string text) => new(PostInlineKind.Text, text);

    private static IReadOnlyList<PostInline> Runs(string line) =>
        PostText.Parse(line).Should().ContainSingle().Which.Should().BeOfType<PostParagraph>().Which.Lines.Should().ContainSingle().Subject;

    private static IEnumerable<string> Lines(PostBlock block) => ((PostParagraph)block).Lines.Select(Joined);

    private static string Joined(IReadOnlyList<PostInline> runs) => string.Concat(runs.Select(run => run.Text));
}
