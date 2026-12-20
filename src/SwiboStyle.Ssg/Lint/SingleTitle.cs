using Markdig.Syntax;

namespace SwiboStyle.Ssg.Lint;

/// <summary>Finds a second top-level heading (<c>#</c>) in a file. A page has one title.</summary>
public sealed class SingleTitle : ISourceRule
{
    /// <inheritdoc />
    public string Id => "SSG102";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var heading in document.Syntax.Descendants<HeadingBlock>().Where(heading => heading.Level == 1).Skip(1))
        {
            report.Add(heading, "The file has more than one top-level heading. Keep one as the title of the page.");
        }
    }
}
