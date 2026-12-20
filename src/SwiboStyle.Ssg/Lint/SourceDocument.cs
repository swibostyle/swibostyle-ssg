using Markdig.Syntax;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Lint;

/// <summary>A Markdown file as a rule sees it: its text, its front matter and its syntax tree.</summary>
public sealed class SourceDocument
{
    private readonly int _bodyStart;
    private readonly List<int> _lineStarts = [0];

    internal SourceDocument(string file, string sourceFile, string text, MarkdownMetadata metadata, int bodyStart, Markdig.Syntax.MarkdownDocument syntax, IReadOnlySet<string> files)
    {
        File = file;
        SourceFile = sourceFile;
        Text = text;
        Metadata = metadata;
        Syntax = syntax;
        Files = files;
        _bodyStart = bodyStart;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\n')
            {
                _lineStarts.Add(index + 1);
            }
        }
    }

    /// <summary>The file as findings name it: the content directory as it was given, and <see cref="SourceFile"/>.</summary>
    public string File { get; }

    /// <summary>The path of the file relative to the content directory, using <c>/</c> separators.</summary>
    public string SourceFile { get; }

    /// <summary>The whole text of the file, front matter included.</summary>
    public string Text { get; }

    /// <summary>The front matter.</summary>
    public MarkdownMetadata Metadata { get; }

    /// <summary>The syntax tree of the text after the front matter, parsed with the options of the site.</summary>
    public Markdig.Syntax.MarkdownDocument Syntax { get; }

    /// <summary>Every file of the content directory, Markdown or not, relative to it and using <c>/</c> separators.</summary>
    public IReadOnlySet<string> Files { get; }

    /// <summary>Where a node of <see cref="Syntax"/> starts in the file, counted from 1.</summary>
    public (int Line, int Column) PositionOf(MarkdownObject node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return PositionAt(_bodyStart + Math.Max(node.Span.Start, 0));
    }

    /// <summary>The line that writes a key of the front matter, counted from 1, or <see langword="null"/> when no line does.</summary>
    public int? LineOfKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        for (var line = 1; line < _lineStarts.Count && _lineStarts[line] <= _bodyStart; line++)
        {
            var start = _lineStarts[line];
            if (string.CompareOrdinal(Text, start, key, 0, key.Length) == 0 && Text.AsSpan(start + key.Length).TrimStart(' ').StartsWith(":"))
            {
                return line + 1;
            }
        }

        return null;
    }

    private (int Line, int Column) PositionAt(int offset)
    {
        var index = _lineStarts.BinarySearch(offset);
        var line = index >= 0 ? index : ~index - 1;
        return (line + 1, offset - _lineStarts[line] + 1);
    }
}
