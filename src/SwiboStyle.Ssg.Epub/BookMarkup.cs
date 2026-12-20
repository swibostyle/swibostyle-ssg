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
        for (var index = 0; index < html.Length; index++, column++)
        {
            if (html[index] == '\n')
            {
                line++;
                column = 0;
                continue;
            }

            if (html[index] != '<')
            {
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
            else if (name is "img" or "audio" or "video" or "source" or "link"
                && html.IndexOf('>', end) is var close
                && html[end..(close < 0 ? html.Length : close)] is var attributes
                && (attributes.Contains("=\"http", StringComparison.OrdinalIgnoreCase)
                    || attributes.Contains("='http", StringComparison.OrdinalIgnoreCase)
                    || attributes.Contains("=\"//", StringComparison.Ordinal)
                    || attributes.Contains("='//", StringComparison.Ordinal)))
            {
                report.Add(line, column, $"<{name}> points to another host. Put the file in the book.");
            }
        }
    }
}
