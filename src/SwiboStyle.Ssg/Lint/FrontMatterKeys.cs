using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds a front matter key that nothing reads, which is usually a key written with the wrong spelling or case.
/// </summary>
/// <param name="alsoKnown">The keys the layouts and the code of the project read, besides the ones the library reads.</param>
public sealed class FrontMatterKeys(params IEnumerable<string> alsoKnown) : ISourceRule
{
    private readonly HashSet<string> _known = new(
        [
            "title", MarkdownTree.RouteKey, MarkdownTree.OutputNameKey, MarkdownPages.DisplayOrderKey,
            MarkdownPages.IncludeIfKey, MarkdownPages.ExcludeIfKey, SourceLinter.DisableKey, .. alsoKnown,
        ],
        StringComparer.Ordinal);

    /// <inheritdoc />
    public string Id => "SSG104";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var key in document.Metadata.Keys.Where(key => !_known.Contains(key)))
        {
            var meant = _known.FirstOrDefault(known => string.Equals(known, key, StringComparison.OrdinalIgnoreCase));
            report.AddAtKey(key, meant is null
                ? $"Nothing reads the front matter key '{key}'. Tell the rule about it if the project does."
                : $"Nothing reads the front matter key '{key}'. Keys are told apart by case: write '{meant}'.");
        }
    }
}
