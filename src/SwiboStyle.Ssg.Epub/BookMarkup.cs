using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SwiboStyle.Ssg.Lint;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Finds markup in a Markdown file that a book cannot carry: scripts, forms and embedded frames written as HTML,
/// and images fetched from another host. Stores refuse some of these and reading systems drop the rest.
/// </summary>
public sealed class BookMarkup : ISourceRule
{
    private static readonly string[] Refused = ["script", "form", "iframe", "embed", "object", "input", "button", "select", "textarea"];

    /// <inheritdoc />
    public string Id => "SSG151";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var node in document.Syntax.Descendants())
        {
            switch (node)
            {
                case LinkInline { IsImage: true, Url: { } url } image when IsRemote(url):
                    report.Add(image, $"The image '{url}' is fetched from another host. Put the file in the book.");
                    break;
                case HtmlInline inline:
                    Tags(inline.Tag, document.PositionOf(inline), report);
                    break;
                case HtmlBlock block:
                    Tags(block.Lines.ToString(), document.PositionOf(block), report);
                    break;
            }
        }
    }

    private static bool IsRemote(string url)
        => url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("//", StringComparison.Ordinal);

    private static void Tags(string html, (int Line, int Column) start, SourceReport report)
    {
        var (line, column) = start;
        var index = 0;
        void Advance(int to)
        {
            for (to = Math.Min(to, html.Length); index < to; index++)
            {
                if (html[index] == '\n')
                {
                    line++;
                    column = 1;
                }
                else
                {
                    column++;
                }
            }
        }

        while (index < html.Length)
        {
            if (html[index] != '<')
            {
                Advance(index + 1);
                continue;
            }

            if (string.CompareOrdinal(html, index, "<!--", 0, 4) == 0)
            {
                var close = html.IndexOf("-->", index + 4, StringComparison.Ordinal);
                Advance(close < 0 ? html.Length : close + 3);
                continue;
            }

            var end = index + 1;
            while (end < html.Length && char.IsAsciiLetterOrDigit(html[end]))
            {
                end++;
            }

            var name = html[(index + 1)..end].ToLowerInvariant();
            if (Refused.Contains(name, StringComparer.Ordinal))
            {
                report.Add(line, column, $"A book cannot carry <{name}>. Reading systems drop it, and stores may refuse the book.");
            }
            else if (name is "img" or "audio" or "video" or "source" or "link" && Attributes(html, end).Any(IsRemoteResource))
            {
                report.Add(line, column, $"<{name}> points to another host. Put the file in the book.");
            }

            Advance(Math.Max(end, index + 1));
        }
    }

    private static bool IsRemoteResource((string Name, string Value) attribute)
        => attribute.Name is "src" or "href" or "poster" && IsRemote(attribute.Value.Trim());

    /// <summary>The attributes of the tag whose name ends at <paramref name="index"/>, names in lower case.</summary>
    private static IEnumerable<(string Name, string Value)> Attributes(string html, int index)
    {
        while (true)
        {
            while (index < html.Length && (char.IsWhiteSpace(html[index]) || html[index] == '/'))
            {
                index++;
            }

            if (index >= html.Length || html[index] == '>')
            {
                yield break;
            }

            var nameStart = index;
            while (index < html.Length && !char.IsWhiteSpace(html[index]) && html[index] is not ('=' or '>' or '/'))
            {
                index++;
            }

            var name = html[nameStart..index].ToLowerInvariant();
            if (name.Length == 0)
            {
                index++;
                continue;
            }

            while (index < html.Length && char.IsWhiteSpace(html[index]))
            {
                index++;
            }

            if (index >= html.Length || html[index] != '=')
            {
                yield return (name, "");
                continue;
            }

            index++;
            while (index < html.Length && char.IsWhiteSpace(html[index]))
            {
                index++;
            }

            if (index >= html.Length)
            {
                yield break;
            }

            int valueStart, valueEnd;
            if (html[index] is '"' or '\'')
            {
                valueStart = index + 1;
                valueEnd = html.IndexOf(html[index], valueStart);
                valueEnd = valueEnd < 0 ? html.Length : valueEnd;
                index = Math.Min(valueEnd + 1, html.Length);
            }
            else
            {
                valueStart = index;
                while (index < html.Length && !char.IsWhiteSpace(html[index]) && html[index] != '>')
                {
                    index++;
                }

                valueEnd = index;
            }

            yield return (name, html[valueStart..valueEnd]);
        }
    }
}
