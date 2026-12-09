using System.Text;

namespace EllieAppointment.Domain.Posts;

public enum PostInlineKind
{
    Text,
    Bold,
    Italic,
    Link,
}

/// <summary>A run of text in one style. <see cref="Url"/> is set only for links, and is always an http or https address.</summary>
public sealed record PostInline(PostInlineKind Kind, string Text, string? Url = null);

public abstract record PostBlock;

/// <summary>A line that started with <c>## </c>.</summary>
public sealed record PostHeading(IReadOnlyList<PostInline> Content) : PostBlock;

/// <summary>Lines separated by single line breaks, which are kept.</summary>
public sealed record PostParagraph(IReadOnlyList<IReadOnlyList<PostInline>> Lines) : PostBlock;

/// <summary>Lines that started with <c>- </c> or <c>* </c>.</summary>
public sealed record PostBulletList(IReadOnlyList<IReadOnlyList<PostInline>> Items) : PostBlock;

/// <summary>
/// The small text format of posts. The result is a list of typed blocks, never HTML: the page draws each block and
/// run with its own tags and escapes all text, so typed HTML or script shows as plain text and cannot run.
/// <list type="bullet">
/// <item>A blank line starts a new paragraph; a single line break is kept.</item>
/// <item><c>## Heading</c> on its own line is a subheading.</item>
/// <item>Lines starting with <c>- </c> or <c>* </c> are a bullet list.</item>
/// <item><c>**bold**</c>, <c>*italic*</c>, and <c>[text](https://address)</c> within a line; a bare http or https
/// address becomes a link. Links to anything but http and https stay plain text.</item>
/// </list>
/// Markers that do not pair up stay as typed.
/// </summary>
public static class PostText
{
    public const int MaxUrlLength = 2000;

    /// <summary>Unix line breaks, no other control characters, no trailing spaces, no blank lines at either end.</summary>
    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'))
        {
            if (character == '\t')
            {
                builder.Append(' ');
            }
            else if (character == '\n' || !char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        var lines = builder.ToString().Split('\n').Select(line => line.TrimEnd());
        return string.Join('\n', lines).Trim('\n', ' ');
    }

    public static IReadOnlyList<PostBlock> Parse(string? text)
    {
        var blocks = new List<PostBlock>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return blocks;
        }

        List<IReadOnlyList<PostInline>>? paragraph = null;
        List<IReadOnlyList<PostInline>>? list = null;

        void Close()
        {
            if (paragraph is not null)
            {
                blocks.Add(new PostParagraph(paragraph));
            }

            if (list is not null)
            {
                blocks.Add(new PostBulletList(list));
            }

            paragraph = null;
            list = null;
        }

        foreach (var rawLine in Normalize(text).Split('\n'))
        {
            var line = rawLine.TrimStart();
            if (line.Length == 0)
            {
                Close();
            }
            else if (HeadingText(line) is { } heading)
            {
                Close();
                blocks.Add(new PostHeading(ParseInline(heading)));
            }
            else if (ListItemText(line) is { } item)
            {
                if (list is null)
                {
                    Close();
                    list = [];
                }

                list.Add(ParseInline(item));
            }
            else
            {
                if (paragraph is null)
                {
                    Close();
                    paragraph = [];
                }

                paragraph.Add(ParseInline(line));
            }
        }

        Close();
        return blocks;
    }

    /// <summary>The text without its markers, on one line, for descriptions and search results.</summary>
    public static string PlainText(string? text)
    {
        var words = Parse(text)
            .SelectMany(block => block switch
            {
                PostHeading heading => [heading.Content],
                PostParagraph paragraph => paragraph.Lines,
                PostBulletList list => list.Items,
                _ => [],
            })
            .SelectMany(runs => string.Concat(runs.Select(run => run.Text)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return string.Join(' ', words);
    }

    /// <summary>The start of <see cref="PlainText"/>, cut after a whole word with an ellipsis when longer than <paramref name="maxLength"/>.</summary>
    public static string Excerpt(string? text, int maxLength)
    {
        var plain = PlainText(text);
        if (plain.Length <= maxLength)
        {
            return plain;
        }

        var cut = plain.LastIndexOf(' ', maxLength - 1);
        return (cut > maxLength / 2 ? plain[..cut] : plain[..(maxLength - 1)]).TrimEnd(',', '.', ';', ':', ' ') + "…";
    }

    public static bool IsValidUrl(string? url) =>
        url is { Length: > 0 and <= MaxUrlLength }
        && !url.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
        && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && !string.IsNullOrEmpty(uri.Host);

    private static string? HeadingText(string line) => line.StartsWith("## ", StringComparison.Ordinal) && line[3..].Trim() is { Length: > 0 } heading ? heading : null;

    private static string? ListItemText(string line) =>
        (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)) && line[2..].Trim() is { Length: > 0 } item ? item : null;

    private static List<PostInline> ParseInline(string line)
    {
        var runs = new List<PostInline>();
        var text = new StringBuilder();

        void Add(PostInline run)
        {
            if (text.Length > 0)
            {
                runs.Add(new PostInline(PostInlineKind.Text, text.ToString()));
                text.Clear();
            }

            runs.Add(run);
        }

        var position = 0;
        while (position < line.Length)
        {
            if (TryLink(line, position, out var link, out var linkEnd)
                || TryBareUrl(line, position, text, out link, out linkEnd)
                || TryStyled(line, position, "**", PostInlineKind.Bold, out link, out linkEnd)
                || TryStyled(line, position, "*", PostInlineKind.Italic, out link, out linkEnd))
            {
                Add(link!);
                position = linkEnd;
                continue;
            }

            text.Append(line[position]);
            position++;
        }

        if (text.Length > 0)
        {
            runs.Add(new PostInline(PostInlineKind.Text, text.ToString()));
        }

        return runs;
    }

    /// <summary><c>[text](https://address)</c>.</summary>
    private static bool TryLink(string line, int start, out PostInline? run, out int end)
    {
        (run, end) = (null, start);
        if (line[start] != '[')
        {
            return false;
        }

        var close = line.IndexOf("](", start + 1, StringComparison.Ordinal);
        var urlEnd = close < 0 ? -1 : line.IndexOf(')', close + 2);
        if (urlEnd < 0)
        {
            return false;
        }

        var label = line[(start + 1)..close].Trim();
        var url = line[(close + 2)..urlEnd].Trim();
        if (label.Length == 0 || label.Contains('[', StringComparison.Ordinal) || !IsValidUrl(url))
        {
            return false;
        }

        (run, end) = (new PostInline(PostInlineKind.Link, label, url), urlEnd + 1);
        return true;
    }

    /// <summary>An address typed as is, at the start of a word; punctuation right after it is not part of it.</summary>
    private static bool TryBareUrl(string line, int start, StringBuilder textBefore, out PostInline? run, out int end)
    {
        (run, end) = (null, start);
        var startsWord = textBefore.Length == 0 ? start == 0 || char.IsWhiteSpace(line[start - 1]) || line[start - 1] == '(' : char.IsWhiteSpace(textBefore[^1]) || textBefore[^1] == '(';
        if (!startsWord || !(line.AsSpan(start).StartsWith("https://", StringComparison.OrdinalIgnoreCase) || line.AsSpan(start).StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var stop = start;
        while (stop < line.Length && !char.IsWhiteSpace(line[stop]))
        {
            stop++;
        }

        while (stop > start && ".,;:!?)'\"".Contains(line[stop - 1], StringComparison.Ordinal))
        {
            stop--;
        }

        var url = line[start..stop];
        if (!IsValidUrl(url))
        {
            return false;
        }

        (run, end) = (new PostInline(PostInlineKind.Link, url, url), stop);
        return true;
    }

    /// <summary><c>**bold**</c> or <c>*italic*</c>: text right inside the markers, not spaces, on the same line.</summary>
    private static bool TryStyled(string line, int start, string marker, PostInlineKind kind, out PostInline? run, out int end)
    {
        (run, end) = (null, start);
        if (!line.AsSpan(start).StartsWith(marker, StringComparison.Ordinal) || (marker == "*" && start + 1 < line.Length && line[start + 1] == '*'))
        {
            return false;
        }

        var contentStart = start + marker.Length;
        var close = contentStart;
        while (true)
        {
            close = line.IndexOf(marker, close, StringComparison.Ordinal);
            if (close < 0)
            {
                return false;
            }

            // A single star next to another star belongs to a bold marker, not to this italic one.
            var isPartOfBold = marker == "*" && close + 1 < line.Length && line[close + 1] == '*';
            if (!isPartOfBold)
            {
                break;
            }

            close += 2;
        }

        var content = line[contentStart..close];
        if (content.Length == 0 || char.IsWhiteSpace(content[0]) || char.IsWhiteSpace(content[^1]))
        {
            return false;
        }

        (run, end) = (new PostInline(kind, content), close + marker.Length);
        return true;
    }
}
