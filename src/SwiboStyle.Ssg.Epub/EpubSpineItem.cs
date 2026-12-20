using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Epub;

/// <summary>One page in the reading order of a book.</summary>
/// <param name="Path">The site path of the page, such as <c>/xhtml/chapter-1/</c>.</param>
/// <param name="Title">The name of the page in the table of contents.</param>
public sealed record EpubSpineItem(string Path, string Title)
{
    /// <summary>Whether the page is listed in the table of contents.</summary>
    public bool InNavigation { get; init; } = true;

    /// <summary>
    /// The role of the page as a landmark of the book, as a value of <c>epub:type</c> such as <c>cover</c>, <c>toc</c> or <c>bodymatter</c>.
    /// The page is not a landmark when omitted.
    /// </summary>
    public string? Landmark { get; init; }

    /// <summary>
    /// The properties of the page in the reading order, such as <c>page-spread-left</c>,
    /// for where the page sits when two are shown side by side.
    /// </summary>
    public string? Properties { get; init; }

    /// <summary>Whether the page is part of the main flow. A page outside it is reached only by a link.</summary>
    public bool Linear { get; init; } = true;

    /// <summary>
    /// The front matter keys <see cref="FromDocuments"/> reads besides the ones the site reads, for a check of the keys a file writes.
    /// </summary>
    public static IReadOnlyList<string> FrontMatterKeys { get; } = ["isNavigationItem", "isGuideItem", "epubType", "epubPageProperty"];

    /// <summary>
    /// Reads the reading order from the front matter of Markdown documents: <c>displayOrder</c> sorts them (files without it keep
    /// their place after those with it), <c>isNavigationItem</c> decides whether a page is in the table of contents,
    /// <c>epubType</c> names it as a landmark when <c>isGuideItem</c> is true, and <c>epubPageProperty</c> gives its spine properties.
    /// </summary>
    public static IReadOnlyList<EpubSpineItem> FromDocuments(IEnumerable<MarkdownDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);

        return documents
            .Select((document, index) => (document, index))
            .OrderBy(entry => entry.document.Metadata.GetInteger("displayOrder") is null)
            .ThenBy(entry => entry.document.Metadata.GetInteger("displayOrder"))
            .ThenBy(entry => entry.index)
            .Select(entry => entry.document)
            .Select(document => new EpubSpineItem(document.Path.Value, document.Title)
            {
                InNavigation = document.Metadata.GetBoolean("isNavigationItem", fallback: true),
                Landmark = document.Metadata.GetBoolean("isGuideItem", fallback: false) ? document.Metadata.GetString("epubType") : null,
                Properties = document.Metadata.GetString("epubPageProperty"),
            })
            .ToList();
    }
}
