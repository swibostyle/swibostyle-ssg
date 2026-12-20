using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds a relative link or image whose file is not in the content directory. Links that leave the directory,
/// absolute links and links to a directory (written with a trailing <c>/</c>, or naming a directory or a page
/// without its extension) are not judged: what they lead to is decided elsewhere.
/// </summary>
public sealed class LinkTargets : ISourceRule
{
    /// <inheritdoc />
    public string Id => "SSG103";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var link in document.Syntax.Descendants<LinkInline>())
        {
            if (link.Url is { Length: > 0 } url
                && !PathOf(url).EndsWith('/')
                && MarkdownTree.SourceFileOf(document.SourceFile, url) is { Length: > 0 } target
                && !IsThere(document.Files, target)
                && !IsThere(document.Files, Uri.UnescapeDataString(target)))
            {
                report.Add(link, $"'{url}' leads to '{target}', and the content directory has no such file.");
            }
        }
    }

    private static string PathOf(string url)
        => url.IndexOfAny(['?', '#']) is >= 0 and var end ? url[..end] : url;

    /// <summary>Whether a target is a file, a directory with files, or a Markdown file named without its extension.</summary>
    private static bool IsThere(IReadOnlySet<string> files, string target)
        => files.Contains(target)
            || files.Any(file => file.StartsWith(target + "/", StringComparison.Ordinal)
                || (file.StartsWith(target + ".", StringComparison.Ordinal) && MarkdownTree.IsMarkdownFile(file) && file.LastIndexOf('.') == target.Length));
}
