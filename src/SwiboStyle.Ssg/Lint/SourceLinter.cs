using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Looks at the sources of a site before anything is written, and reports what its rules find with the file and line.
/// </summary>
/// <remarks>
/// A source turns a rule off with a comment: <c>&lt;!-- lint-disable-next-line ID --&gt;</c> for the line after it,
/// or <c>&lt;!-- lint-disable ID --&gt;</c> up to <c>&lt;!-- lint-enable ID --&gt;</c>. Without an identifier the comment
/// speaks of every rule. The front matter key <c>lintDisable</c> turns rules off for the whole file.
/// </remarks>
public sealed class SourceLinter
{
    /// <summary>The front matter key that lists the rules a file turns off.</summary>
    public const string DisableKey = "lintDisable";

    /// <summary>The identifier of the finding reported when the front matter of a file cannot be read.</summary>
    public const string UnreadableFrontMatterId = "SSG100";

    private readonly List<(ISourceRule Rule, DiagnosticSeverity Severity)> _rules = [];

    /// <summary>A linter with the rules about structure that hold for any site.</summary>
    public static SourceLinter CreateDefault()
        => new SourceLinter()
            .Add(new HeadingLevels())
            .Add(new SingleTitle())
            .Add(new LinkTargets(), DiagnosticSeverity.Error)
            .Add(new FrontMatterKeys());

    /// <summary>
    /// Adds the rules about accessibility, whose identifiers start with <c>SSGA</c>: what a reader who listens to
    /// the book, or reads it enlarged, would miss.
    /// </summary>
    /// <param name="severity">How much their findings matter.</param>
    public SourceLinter AddAccessibility(DiagnosticSeverity severity = DiagnosticSeverity.Warning)
        => Add(new ImageAlternativeText(), severity)
            .Add(new AdjacentRubies(), severity)
            .Add(new RubyEmphasisMarks(), severity)
            .Add(new RubySmallKana(), severity)
            .Add(new SpacedWords(), severity)
            .Add(new LinkText(), severity);

    /// <summary>Adds a rule, or replaces the rule with the same identifier.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="severity">How much its findings matter.</param>
    public SourceLinter Add(ISourceRule rule, DiagnosticSeverity severity = DiagnosticSeverity.Warning)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule.Id);
        Remove(rule.Id);
        _rules.Add((rule, severity));
        return this;
    }

    /// <summary>Takes a rule out by its identifier.</summary>
    public SourceLinter Remove(string id)
    {
        _rules.RemoveAll(entry => string.Equals(entry.Rule.Id, id, StringComparison.Ordinal));
        return this;
    }

    /// <summary>Checks every Markdown file under a directory.</summary>
    /// <param name="contentDirectory">The directory, as given to <c>MapMarkdownPages</c>.</param>
    /// <param name="options">The Markdown options of the site, so that the files are read the way the site reads them.</param>
    /// <returns>What was found, in order of file and line.</returns>
    public IReadOnlyList<SiteDiagnostic> CheckMarkdown(string contentDirectory, MarkdownOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentDirectory);
        options ??= MarkdownOptions.Default;

        var files = Directory
            .EnumerateFiles(contentDirectory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(contentDirectory, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(file => !RefusedPaths.IsRefused(file))
            .ToHashSet(StringComparer.Ordinal);

        var found = new List<SiteDiagnostic>();
        foreach (var sourceFile in files.Where(MarkdownTree.IsMarkdownFile).Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(Path.Combine(contentDirectory, sourceFile));
            found.AddRange(Check(contentDirectory.TrimEnd('/', '\\') + "/" + sourceFile, sourceFile, text, options, files));
        }

        return found;
    }

    /// <summary>Checks the text of one Markdown file.</summary>
    /// <param name="sourceFile">The path of the file relative to the content directory, using <c>/</c> separators.</param>
    /// <param name="text">The text of the file.</param>
    /// <param name="options">The Markdown options of the site.</param>
    /// <param name="files">The files of the content directory, for rules that look at what a link leads to. Only this file when omitted.</param>
    public IReadOnlyList<SiteDiagnostic> CheckText(string sourceFile, string text, MarkdownOptions? options = null, IEnumerable<string>? files = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceFile);
        ArgumentNullException.ThrowIfNull(text);
        return Check(sourceFile, sourceFile, text, options ?? MarkdownOptions.Default, (files ?? [sourceFile]).ToHashSet(StringComparer.Ordinal));
    }

    private List<SiteDiagnostic> Check(string file, string sourceFile, string text, MarkdownOptions options, IReadOnlySet<string> files)
    {
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        MarkdownMetadata metadata;
        string body;
        try
        {
            (metadata, body) = MarkdownMetadata.Split(sourceFile, text);
        }
        catch (FormatException unreadable)
        {
            return [Unreadable(file, sourceFile, unreadable.Message)];
        }

        var syntax = MarkdownTree.ParseSyntax(body, options);
        var document = new SourceDocument(file, sourceFile, text, metadata, text.Length - body.Length, syntax, files);
        var found = new List<SiteDiagnostic>();
        var switches = Switches(document);
        var offForFile = metadata.GetList(DisableKey);
        foreach (var (rule, severity) in _rules)
        {
            var id = rule.Id;
            rule.Check(document, new SourceReport(document, id, severity, found, line => IsOff(switches, id, line), rule.References ?? []));
        }

        return [.. found
            .Where(diagnostic => !offForFile.Contains(diagnostic.Id, StringComparer.Ordinal) && !(diagnostic.Line is { } line && IsOff(switches, diagnostic.Id, line)))
            .OrderBy(diagnostic => diagnostic.Line ?? 0)
            .ThenBy(diagnostic => diagnostic.Column ?? 0)];
    }

    /// <summary>The refusal of a front matter as a finding. The reader names the place as <c>file(line): </c> ahead of the reason.</summary>
    private static SiteDiagnostic Unreadable(string file, string sourceFile, string message)
    {
        int? line = null;
        var close = message.IndexOf("): ", sourceFile.Length, StringComparison.Ordinal);
        if (message.StartsWith(sourceFile + "(", StringComparison.Ordinal)
            && close > 0
            && int.TryParse(message.AsSpan(sourceFile.Length + 1, close - sourceFile.Length - 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            line = number;
            message = char.ToUpperInvariant(message[close + 3]) + message[(close + 4)..];
        }

        return new(UnreadableFrontMatterId, DiagnosticSeverity.Error, message) { File = file, Line = line };
    }

    private static bool IsOff(List<Switch> switches, string id, int line)
    {
        var off = false;
        foreach (var entry in switches.Where(entry => entry.Speaks(id)))
        {
            if (entry.Kind == SwitchKind.NextLine)
            {
                if (entry.Line + 1 == line)
                {
                    return true;
                }
            }
            else if (entry.Line < line)
            {
                off = entry.Kind == SwitchKind.Off;
            }
        }

        return off;
    }

    private static List<Switch> Switches(SourceDocument document)
    {
        var switches = new List<Switch>();
        foreach (var node in document.Syntax.Descendants())
        {
            var comment = node switch
            {
                HtmlInline inline => inline.Tag,
                HtmlBlock { Type: HtmlBlockType.Comment } block => block.Lines.ToString(),
                _ => null,
            };
            if (comment is null || !comment.StartsWith("<!--", StringComparison.Ordinal) || !comment.TrimEnd().EndsWith("-->", StringComparison.Ordinal))
            {
                continue;
            }

            var words = comment.Trim()[4..^3].Split([' ', '\t', ',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            SwitchKind? kind = words is [var word, ..]
                ? word switch
                {
                    "lint-disable-next-line" => SwitchKind.NextLine,
                    "lint-disable" => SwitchKind.Off,
                    "lint-enable" => SwitchKind.On,
                    _ => null,
                }
                : null;
            if (kind is { } known)
            {
                var lastLine = document.PositionOf(node).Line + comment.TrimEnd().Count(character => character == '\n');
                switches.Add(new(known, lastLine, words[1..]));
            }
        }

        return switches;
    }

    private enum SwitchKind
    {
        NextLine,
        Off,
        On,
    }

    private sealed record Switch(SwitchKind Kind, int Line, string[] Ids)
    {
        public bool Speaks(string id) => Ids.Length == 0 || Ids.Contains(id, StringComparer.Ordinal);
    }
}
