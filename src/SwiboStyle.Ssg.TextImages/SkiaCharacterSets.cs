using SkiaSharp;
using SwiboStyle.Ssg.Lint;

namespace SwiboStyle.Ssg.TextImages;

/// <summary>Reads sets of characters from fonts, for the rules that check the characters of a source.</summary>
public static class SkiaCharacterSets
{
    /// <summary>The characters a font file has a glyph for.</summary>
    /// <param name="fontFile">The font file (TrueType or OpenType).</param>
    /// <param name="index">Which font of a collection (<c>.ttc</c>) to read.</param>
    /// <exception cref="InvalidDataException">The file is not a font that can be read.</exception>
    public static CharacterSet FromFont(string fontFile, int index = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(fontFile);
        using var typeface = SKTypeface.FromFile(fontFile, index)
            ?? throw new InvalidDataException($"'{fontFile}' is not a font that can be read.");

        using var font = new SKFont(typeface);
        const int Block = 0x1000;
        var ranges = new List<(int First, int Last)>();
        var codePoints = new int[Block];
        int? start = null;
        for (var first = 0; first <= 0x10FFFF; first += Block)
        {
            for (var offset = 0; offset < Block; offset++)
            {
                codePoints[offset] = first + offset;
            }

            var glyphs = font.GetGlyphs(codePoints);
            for (var offset = 0; offset < Block; offset++)
            {
                if (glyphs[offset] != 0)
                {
                    start ??= first + offset;
                }
                else if (start is { } from)
                {
                    ranges.Add((from, first + offset - 1));
                    start = null;
                }
            }
        }

        if (start is { } open)
        {
            ranges.Add((open, 0x10FFFF));
        }

        return CharacterSet.FromRanges(ranges);
    }
}
