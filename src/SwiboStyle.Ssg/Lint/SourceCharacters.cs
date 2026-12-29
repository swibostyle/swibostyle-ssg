using System.Globalization;
using System.Text;

namespace SwiboStyle.Ssg.Lint;

/// <summary>Walks the characters of a source file with the line and column of each, for the rules about characters.</summary>
internal static class SourceCharacters
{
    /// <summary>Every character of the file, front matter included, with its place counted from 1.</summary>
    public static IEnumerable<(Rune Character, int Line, int Column)> Of(SourceDocument document)
    {
        var line = 1;
        var column = 1;
        foreach (var rune in document.Text.EnumerateRunes())
        {
            yield return (rune, line, column);
            if (rune.Value == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column += rune.Utf16SequenceLength;
            }
        }
    }

    /// <summary>A character as a message names it: the character in quotes and its code point.</summary>
    public static string Name(Rune character) => $"'{character}' ({CodePoint(character)})";

    /// <summary>The code point of a character as <c>U+3042</c>.</summary>
    public static string CodePoint(Rune character) => string.Create(CultureInfo.InvariantCulture, $"U+{character.Value:X4}");
}
