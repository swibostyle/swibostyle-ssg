using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds a relative link or image whose file is not in the content directory. Links that leave the directory,
/// absolute links and links to a directory are not judged: what they lead to is decided elsewhere.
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
                && MarkdownTree.SourceFileOf(document.SourceFile, url) is { } target
                && target.LastIndexOf('.') > target.LastIndexOf('/')
                && !document.Files.Contains(target)
                && !document.Files.Contains(Uri.UnescapeDataString(target)))
            {
                report.Add(link, $"'{url}' leads to '{target}', and the content directory has no such file.");
            }
        }
    }
}
