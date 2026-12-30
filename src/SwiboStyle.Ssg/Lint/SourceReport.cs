using Markdig.Syntax;

namespace SwiboStyle.Ssg.Lint;

/// <summary>Collects what one rule finds in one file.</summary>
public sealed class SourceReport
{
    private readonly SourceDocument _document;
    private readonly string _id;
    private readonly DiagnosticSeverity _severity;
    private readonly List<SiteDiagnostic> _found;
    private readonly Func<int, bool> _isOff;
    private readonly IReadOnlyList<string> _references;

    internal SourceReport(SourceDocument document, string id, DiagnosticSeverity severity, List<SiteDiagnostic> found, Func<int, bool> isOff, IReadOnlyList<string> references)
    {
        _references = references;
        _isOff = isOff;
        _document = document;
        _id = id;
        _severity = severity;
        _found = found;
    }

    /// <summary>
    /// Whether a comment in the file turns the rule off on a line, counted from 1. A finding on such a line is dropped
    /// without asking. A rule asks when it gathers several places into one finding, so that a place the writer has
    /// allowed neither counts nor hides the others.
    /// </summary>
    public bool IsOff(int line) => _isOff(line);

    /// <summary>Reports a finding at a node of the syntax tree.</summary>
    public void Add(MarkdownObject node, string message)
    {
        var (line, column) = _document.PositionOf(node);
        Add(line, column, message);
    }

    /// <summary>Reports a finding at the line that writes a key of the front matter.</summary>
    public void AddAtKey(string key, string message)
        => _found.Add(new(_id, _severity, message) { File = _document.File, Line = _document.LineOfKey(key), References = _references });

    /// <summary>Reports a finding at a line and column of the file, counted from 1.</summary>
    public void Add(int line, int column, string message)
        => _found.Add(new(_id, _severity, message) { File = _document.File, Line = line, Column = column, References = _references });

    /// <summary>Reports a finding about the file as a whole.</summary>
    public void Add(string message)
        => _found.Add(new(_id, _severity, message) { File = _document.File, References = _references });
}
