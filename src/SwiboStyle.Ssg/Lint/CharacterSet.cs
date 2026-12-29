using System.Globalization;
using System.Text;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// A set of Unicode code points, such as what a font holds or what a store shows. <see cref="AllowedCharacters"/>
/// reports the characters of a source that are outside one.
/// </summary>
public sealed class CharacterSet
{
    private const int Last = 0x10FFFF;

    private readonly int[] _firsts;
    private readonly int[] _lasts;

    private CharacterSet(IEnumerable<(int First, int Last)> ranges)
    {
        var merged = new List<(int First, int Last)>();
        foreach (var range in ranges.OrderBy(range => range.First))
        {
            if (merged.Count > 0 && range.First <= merged[^1].Last + 1)
            {
                merged[^1] = (merged[^1].First, Math.Max(merged[^1].Last, range.Last));
            }
            else
            {
                merged.Add(range);
            }
        }

        _firsts = [.. merged.Select(range => range.First)];
        _lasts = [.. merged.Select(range => range.Last)];
        Count = merged.Sum(range => range.Last - range.First + 1);
    }

    /// <summary>The Basic Multilingual Plane: every code point up to U+FFFF.</summary>
    public static CharacterSet BasicMultilingualPlane { get; } = FromRanges([(0, 0xFFFF)]);

    /// <summary>How many code points the set holds.</summary>
    public int Count { get; }

    /// <summary>A set of the code points from the first to the last of each range, both included.</summary>
    public static CharacterSet FromRanges(IEnumerable<(int First, int Last)> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        var list = ranges.ToList();
        foreach (var (first, last) in list)
        {
            if (first < 0 || last > Last || first > last)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"U+{first:X4} to U+{last:X4} is not a range of code points."), nameof(ranges));
            }
        }

        return new(list);
    }

    /// <summary>A set of the characters of a string.</summary>
    public static CharacterSet Of(string characters)
    {
        ArgumentNullException.ThrowIfNull(characters);
        return new(characters.EnumerateRunes().Select(rune => (rune.Value, rune.Value)));
    }

    /// <summary>Reads a set from a file in the form <see cref="Parse"/> reads.</summary>
    public static CharacterSet FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Parse(File.ReadAllText(path), path);
    }

    /// <summary>
    /// Reads a set from text with one code point in hexadecimal on a line (<c>2f9f4</c>, <c>U+3042</c> or <c>0x3042</c>),
    /// or a range of them (<c>3041-3096</c> or <c>3041..3096</c>). Empty lines and what follows a <c>#</c> are skipped.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="name">What to call the text when a line cannot be read.</param>
    /// <exception cref="FormatException">A line is not a code point or a range.</exception>
    public static CharacterSet Parse(string text, string name = "the character list")
    {
        ArgumentNullException.ThrowIfNull(text);
        var ranges = new List<(int First, int Last)>();
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var comment = raw.IndexOf('#', StringComparison.Ordinal);
            var line = (comment < 0 ? raw : raw[..comment]).Trim().TrimStart('\uFEFF');
            if (line.Length == 0)
            {
                continue;
            }

            var separator = line.IndexOf("..", StringComparison.Ordinal);
            var width = 2;
            if (separator < 0)
            {
                separator = line.IndexOf('-', StringComparison.Ordinal);
                width = 1;
            }

            var first = CodePoint(separator < 0 ? line : line[..separator]);
            var last = separator < 0 ? first : CodePoint(line[(separator + width)..]);
            if (first is not { } from || last is not { } to || from > to)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{name}({number}): '{line}' is not a code point or a range of code points in hexadecimal."));
            }

            ranges.Add((from, to));
        }

        return new(ranges);
    }

    /// <summary>Whether the set holds a code point.</summary>
    public bool Contains(int codePoint)
    {
        var index = Array.BinarySearch(_firsts, codePoint);
        if (index < 0)
        {
            index = ~index - 1;
        }

        return index >= 0 && codePoint <= _lasts[index];
    }

    /// <summary>Whether the set holds a character.</summary>
    public bool Contains(Rune character) => Contains(character.Value);

    /// <summary>A set of what this set or another holds.</summary>
    public CharacterSet Union(CharacterSet other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new(Ranges().Concat(other.Ranges()));
    }

    private IEnumerable<(int First, int Last)> Ranges() => _firsts.Zip(_lasts);

    private static int? CodePoint(string text)
    {
        text = text.Trim();
        if (text.StartsWith("U+", StringComparison.OrdinalIgnoreCase) || text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        return text.Length is > 0 and <= 6
            && int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            && value <= Last
            ? value
            : null;
    }
}
