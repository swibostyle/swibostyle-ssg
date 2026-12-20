using Markdig.Syntax;

namespace SwiboStyle.Ssg.Lint;

/// <summary>Finds a heading that goes more than one level deeper than the heading before it (<c>##</c> followed by <c>####</c>).</summary>
public sealed class HeadingLevels : ISourceRule
{
    /// <inheritdoc />
    public string Id => "SSG101";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        var previous = 0;
        foreach (var heading in document.Syntax.Descendants<HeadingBlock>())
        {
            if (previous > 0 && heading.Level > previous + 1)
            {
                report.Add(heading, $"A level {heading.Level} heading follows a level {previous} heading. Go one level deeper at a time.");
            }

            previous = heading.Level;
        }
    }
}
