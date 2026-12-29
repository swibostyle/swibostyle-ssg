using System.Text;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds radicals written where an ideograph was meant (U+2F92 for 見). Text copied from a PDF carries them when the
/// PDF names several code points for one glyph. They look the same, and searching, reading aloud and ruby all miss them.
/// </summary>
public sealed class RadicalCharacters : ISourceRule
{
    private static readonly Dictionary<int, int> Ideographs = CharacterData.Radicals.ToDictionary(pair => pair.Radical, pair => pair.Ideograph);

    /// <inheritdoc />
    public string Id => "SSGC001";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var (character, line, column) in SourceCharacters.Of(document))
        {
            if (character.Value is (>= 0x2E80 and <= 0x2EFF) or (>= 0x2F00 and <= 0x2FDF))
            {
                report.Add(line, column, Ideographs.TryGetValue(character.Value, out var ideograph)
                    ? $"{SourceCharacters.Name(character)} is a radical, not the ideograph {SourceCharacters.Name(new Rune(ideograph))}. Write the ideograph."
                    : $"{SourceCharacters.Name(character)} is a radical, not an ideograph. Write the ideograph it stands for.");
            }
        }
    }
}
