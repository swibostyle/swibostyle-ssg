using SwiboStyle.Ssg.Lint;

namespace SwiboStyle.Ssg.TextImages;

/// <summary>Characters that a book shows as images, and the font they are drawn with.</summary>
/// <param name="Font">The font file.</param>
/// <param name="Characters">The characters. Each must have a glyph in the font.</param>
public sealed record SkiaGaiji(string Font, CharacterSet Characters)
{
    /// <summary>Which font of the file is used, counted from 0, when the file is a collection of fonts (<c>.ttc</c>).</summary>
    public int FontIndex { get; init; }

    /// <summary>
    /// What is read aloud for a character, by the character: its reading, or a character of the same meaning
    /// that a voice knows. A character without an entry is read as itself.
    /// </summary>
    public IReadOnlyDictionary<string, string> Readings { get; init; } = new Dictionary<string, string>();
}
