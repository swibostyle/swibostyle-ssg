using System.Globalization;
using System.Text;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds a word whose characters each carry a ruby of their own, as in <c>漢《かん》字《じ》</c>. A reading system
/// that reads both the base and the reading aloud then says "kan kan ji ji". One ruby over the word reads as the word.
/// Rubies on words of more than one character that stand side by side are left alone.
/// </summary>
public sealed class AdjacentRubies : ISourceRule
{
    /// <inheritdoc />
    public string Id => "SSGA002";

    /// <inheritdoc />
    public IReadOnlyList<string> References { get; } = ["METI guidebook 2.3.2"];

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var first in document.Syntax.Descendants<RubyInline>().Where(ruby => ruby.PreviousSibling is not RubyInline))
        {
            var run = new List<RubyInline> { first };
            while (run[^1].NextSibling is RubyInline next)
            {
                run.Add(next);
            }

            if (run.Count > 1 && run.TrueForAll(ruby => new StringInfo(ruby.BaseText).LengthInTextElements == 1))
            {
                var word = string.Concat(run.Select(ruby => ruby.BaseText));
                var reading = string.Concat(run.Select(ruby => ruby.Reading));
                report.Add(first, $"'{word}' is written as {run.Count} rubies in a row, which may be read aloud piece by piece. Write one ruby: ｜{word}《{reading}》.");
            }
        }
    }
}

/// <summary>
/// Finds emphasis dots written as a ruby, as in <c>｜大事《・・》</c>. Read aloud, the dots are spoken or the
/// word is skipped. Emphasis is a matter of style: write <c>《《大事》》</c> or <c>**大事**</c> and let the stylesheet draw the dots.
/// </summary>
public sealed class RubyEmphasisMarks : ISourceRule
{
    private const string Marks = "・･﹅﹆●○◎•◦‥…゛、丶";

    /// <inheritdoc />
    public string Id => "SSGA003";

    /// <inheritdoc />
    public IReadOnlyList<string> References { get; } = ["METI guidebook 2.3.3"];

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var ruby in document.Syntax.Descendants<RubyInline>().Where(ruby => ruby.Reading.All(Marks.Contains)))
        {
            report.Add(ruby, $"The ruby on '{ruby.BaseText}' holds only emphasis marks, which are read aloud in place of the word or with it. Write the emphasis as emphasis and draw the marks in the stylesheet.");
        }
    }
}

/// <summary>
/// Finds a file whose rubies never use small kana although some read as if they should, as in <c>しようかき</c>
/// for <c>しょうかき</c>. Print sets rubies in full-size kana by custom; read aloud, they become other words.
/// Whether a reading is meant cannot be decided, so a file is reported once, and only when no ruby in it has a small kana.
/// </summary>
public sealed class RubySmallKana : ISourceRule
{
    private const string Small = "ゃゅょっぁぃぅぇぉゎャュョッァィゥェォヮ";
    private const string BeforeGlide = "きしちにひみりぎじぢびぴキシチニヒミリギジヂビピ";
    private const string Glides = "やゆよヤユヨ";
    private const string AfterStop = "かきくけこさしすせそたちつてとぱぴぷぺぽカキクケコサシスセソタチツテトパピプペポ";

    /// <inheritdoc />
    public string Id => "SSGA004";

    /// <inheritdoc />
    public IReadOnlyList<string> References { get; } = ["METI guidebook 2.3.1"];

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        var rubies = document.Syntax.Descendants<RubyInline>().Where(ruby => !report.IsOff(document.PositionOf(ruby).Line)).ToList();
        if (rubies.Exists(ruby => ruby.Reading.Any(Small.Contains)))
        {
            return;
        }

        var doubtful = rubies.Where(ruby => MayNeedSmallKana(ruby.Reading)).ToList();
        if (doubtful.Count > 0)
        {
            var others = doubtful.Count == 1 ? "" : $" and {doubtful.Count - 1} more";
            report.Add(doubtful[0], $"No ruby in the file uses small kana, and '{doubtful[0].Reading}'{others} may need one (ゃ, ゅ, ょ or っ). Read aloud, full-size kana are read as they are written.");
        }
    }

    private static bool MayNeedSmallKana(string reading)
    {
        for (var index = 1; index < reading.Length; index++)
        {
            if (Glides.Contains(reading[index]) && BeforeGlide.Contains(reading[index - 1]))
            {
                return true;
            }

            if (reading[index] is 'つ' or 'ツ' && index + 1 < reading.Length && AfterStop.Contains(reading[index + 1]))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Finds a word spread out with spaces, as in <c>目　次</c>, which is read aloud character by character
/// ("me, tsugi"). Spacing between characters is a matter of style (<c>letter-spacing</c>).
/// </summary>
public sealed class SpacedWords : ISourceRule
{
    /// <inheritdoc />
    public string Id => "SSGA005";

    /// <inheritdoc />
    public IReadOnlyList<string> References { get; } = ["WCAG 1.3.2", "METI guidebook 2.2.4"];

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var literal in document.Syntax.Descendants<LiteralInline>())
        {
            var text = literal.Content.ToString();
            var index = 0;
            while (index < text.Length)
            {
                var end = SpacedRun(text, index, out var word);
                if (end > index)
                {
                    var (line, column) = document.PositionOf(literal);
                    report.Add(line, column + index, $"'{text[index..end]}' spreads a word out with spaces, and may be read aloud one character at a time. Write '{word}' and space it in the stylesheet.");
                    index = end;
                }
                else
                {
                    index++;
                }
            }
        }
    }

    /// <summary>
    /// The end of a run of two or more single Japanese characters with spaces between them that starts at an
    /// index, or the index itself when no such run starts there. A character beside another without a space
    /// belongs to a word, and is not part of a run.
    /// </summary>
    private static int SpacedRun(string text, int start, out string word)
    {
        word = "";
        if (!IsWordCharacter(text[start]) || (start > 0 && !IsSpace(text[start - 1])))
        {
            return start;
        }

        var characters = new StringBuilder().Append(text[start]);
        var end = start + 1;
        while (true)
        {
            var next = end;
            while (next < text.Length && IsSpace(text[next]))
            {
                next++;
            }

            if (next == end || next >= text.Length || !IsWordCharacter(text[next]))
            {
                break;
            }

            characters.Append(text[next]);
            end = next + 1;
        }

        if (characters.Length < 2 || (end < text.Length && !IsSpace(text[end]) && IsWordCharacter(text[end])))
        {
            return start;
        }

        word = characters.ToString();
        return end;
    }

    private static bool IsSpace(char character) => character is ' ' or '\u00A0' or '\u3000';

    private static bool IsWordCharacter(char character)
        => character is (>= '\u3041' and <= '\u3096') or (>= '\u30A1' and <= '\u30FA') or '\u30FC' or (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF') or '々';
}
