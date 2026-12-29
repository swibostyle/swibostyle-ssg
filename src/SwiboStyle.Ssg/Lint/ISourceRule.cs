namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// One thing to look for in a source file before anything is written. A project can add rules of its own,
/// about its structure or about its prose.
/// </summary>
public interface ISourceRule
{
    /// <summary>The identifier findings carry, without spaces. It is also what a source writes to turn the rule off.</summary>
    string Id { get; }

    /// <summary>
    /// The standards and guides the rule comes from, each as a short name such as <c>WCAG 1.1.1</c>. Every finding
    /// of the rule carries them.
    /// </summary>
    IReadOnlyList<string> References => [];

    /// <summary>Looks at one file and reports what it finds.</summary>
    /// <param name="document">The file.</param>
    /// <param name="report">Where to report.</param>
    void Check(SourceDocument document, SourceReport report);
}
