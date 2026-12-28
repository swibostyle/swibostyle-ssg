using System.Text;
using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.TextImages;

/// <summary>Finds, in text, the emoji and the kana with a voiced mark that no single code point stands for.</summary>
internal static class TextRuns
{
    private const int VariationText = 0xFE0E;
    private const int VariationEmoji = 0xFE0F;
    private const int Joiner = 0x200D;
    private const int Keycap = 0x20E3;
    private const int TagEnd = 0xE007F;

    private const string Voiceable = "かきくけこさしすせそたちつてとはひふへほうゝカキクケコサシスセソタチツテトハヒフヘホウワヰヱヲヽ";
    private const string SemiVoiceable = "はひふへほハヒフヘホ";

    /// <summary>Finds the runs, in order.</summary>
    /// <param name="text">The text to look in.</param>
    /// <param name="emoji">Whether emoji are looked for.</param>
    /// <param name="voicedMarks">Whether kana with a voiced mark are looked for.</param>
    /// <param name="spacingMarks">Whether a mark typed as a character of its own (<c>゛</c>, <c>゜</c>) counts, besides the combining ones.</param>
    /// <param name="spacingMarksOnVoicedKana">Whether such a mark also counts after a kana that has a voiced form of its own (<c>う゛</c>).</param>
    public static IReadOnlyList<TextImageRun> Find(string text, bool emoji, bool voicedMarks, bool spacingMarks, bool spacingMarksOnVoicedKana = false)
    {
        List<TextImageRun>? runs = null;
        var index = 0;
        while (index < text.Length)
        {
            var length = emoji ? EmojiAt(text, index) : 0;
            if (length == 0 && voicedMarks)
            {
                length = VoicedAt(text, index, spacingMarks, spacingMarksOnVoicedKana);
            }

            if (length > 0)
            {
                (runs ??= []).Add(new TextImageRun(index, length));
                index += length;
            }
            else
            {
                index += Rune.TryGetRuneAt(text, index, out var rune) ? rune.Utf16SequenceLength : 1;
            }
        }

        return runs ?? (IReadOnlyList<TextImageRun>)[];
    }

    /// <summary>Whether a run is a kana with a voiced mark, and if so, its letter and whether the mark is the semi-voiced one.</summary>
    public static bool IsVoiced(string run, out Rune letter, out bool semiVoiced)
    {
        letter = default;
        semiVoiced = false;
        if (!Rune.TryGetRuneAt(run, 0, out letter) || letter.Utf16SequenceLength >= run.Length)
        {
            return false;
        }

        var mark = run[letter.Utf16SequenceLength];
        semiVoiced = mark is '\u309A' or '\u309C';
        return mark is >= '\u3099' and <= '\u309C';
    }

    private static int VoicedAt(string text, int index, bool spacingMarks, bool spacingMarksOnVoicedKana)
    {
        if (!Rune.TryGetRuneAt(text, index, out var letter) || !IsLetter(letter.Value))
        {
            return 0;
        }

        var after = index + letter.Utf16SequenceLength;
        if (after >= text.Length)
        {
            return 0;
        }

        var mark = text[after];
        var known = mark switch
        {
            '\u3099' => Voiceable,
            '\u309A' => SemiVoiceable,
            '\u309B' when spacingMarks => Voiceable,
            '\u309C' when spacingMarks => SemiVoiceable,
            _ => null,
        };

        if (known is null)
        {
            return 0;
        }

        var typedApart = mark is '\u309B' or '\u309C';
        var hasSingleForm = letter.IsBmp && known.Contains((char)letter.Value, StringComparison.Ordinal);
        return hasSingleForm && !(typedApart && spacingMarksOnVoicedKana) ? 0 : letter.Utf16SequenceLength + 1;
    }

    /// <summary>
    /// Hiragana, katakana, ideographs, and the full-width exclamation and question marks: what a voiced mark is put on for effect.
    /// </summary>
    private static bool IsLetter(int value)
        => value is (>= 0x3041 and <= 0x3096) or (>= 0x30A1 and <= 0x30FA) or (>= 0x31F0 and <= 0x31FF)
            or 0x3005 or (>= 0x3400 and <= 0x4DBF) or (>= 0x4E00 and <= 0x9FFF) or 0xFF01 or 0xFF1F;

    /// <summary>The length of the emoji sequence that starts at <paramref name="index"/>, or 0.</summary>
    private static int EmojiAt(string text, int index)
    {
        var position = index;
        if (!Element(text, ref position, afterJoiner: false))
        {
            return 0;
        }

        while (Peek(text, position) == Joiner)
        {
            var next = position + 1;
            if (!Element(text, ref next, afterJoiner: true))
            {
                break;
            }

            position = next;
        }

        return position - index;
    }

    private static bool Element(string text, ref int position, bool afterJoiner)
    {
        var first = Peek(text, position);
        if (first < 0)
        {
            return false;
        }

        var after = position + new Rune(first).Utf16SequenceLength;
        var next = Peek(text, after);
        if (IsRegionalIndicator(first) && IsRegionalIndicator(next))
        {
            position = after + 2;
            return true;
        }

        if (first is (>= '0' and <= '9') or '#' or '*')
        {
            var keycapAt = next == VariationEmoji ? after + 1 : after;
            if (Peek(text, keycapAt) != Keycap)
            {
                return false;
            }

            position = keycapAt + 1;
            return true;
        }

        if (first <= 0x7F)
        {
            return false;
        }

        if (next == VariationEmoji && (In(EmojiData.Emoji, first) || In(EmojiData.ExtendedPictographic, first)))
        {
            after++;
        }
        else if (IsModifier(next) && In(EmojiData.ModifierBase, first))
        {
        }
        else if (afterJoiner
            ? !(In(EmojiData.Emoji, first) || In(EmojiData.ExtendedPictographic, first))
            : !In(EmojiData.EmojiPresentation, first) || next == VariationText)
        {
            return false;
        }

        if (IsModifier(Peek(text, after)))
        {
            after += 2;
        }

        var tags = after;
        while (Peek(text, tags) is >= 0xE0020 and <= 0xE007E)
        {
            tags += 2;
        }

        if (tags > after && Peek(text, tags) == TagEnd)
        {
            after = tags + 2;
        }

        position = after;
        return true;
    }

    private static int Peek(string text, int index)
        => index < text.Length && Rune.TryGetRuneAt(text, index, out var rune) ? rune.Value : -1;

    private static bool IsModifier(int value) => value is >= 0x1F3FB and <= 0x1F3FF;

    private static bool IsRegionalIndicator(int value) => value is >= 0x1F1E6 and <= 0x1F1FF;

    private static bool In((int First, int Last)[] ranges, int value)
    {
        var low = 0;
        var high = ranges.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (value < ranges[middle].First)
            {
                high = middle - 1;
            }
            else if (value > ranges[middle].Last)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }
}
