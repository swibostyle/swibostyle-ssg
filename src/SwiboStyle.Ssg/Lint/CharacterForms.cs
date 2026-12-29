using System.Text;

namespace SwiboStyle.Ssg.Lint;

/// <summary>Which of two code points a writing environment gives for the same character of Shift_JIS.</summary>
public enum CharacterFamily
{
    /// <summary>What JIS and most systems give: the wave dash U+301C, the minus sign U+2212.</summary>
    Jis,

    /// <summary>What Windows gives: the fullwidth tilde U+FF5E, the fullwidth hyphen-minus U+FF0D.</summary>
    Windows,
}

/// <summary>
/// Finds characters that look the same and have two code points depending on where the text was written, such as the
/// wave dash (U+301C) and the fullwidth tilde (U+FF5E). Without a family, it reports a file that writes one character
/// both ways. With a family, it reports every character of the other one.
/// </summary>
/// <param name="preferred">The family the sources keep to, or <see langword="null"/> to report only a mixture.</param>
public sealed class CharacterForms(CharacterFamily? preferred = null) : ISourceRule
{
    private static readonly (int Jis, int Windows, string Name, bool HasFamily)[] Pairs =
    [
        (0x301C, 0xFF5E, "wave dash", true),
        (0x2016, 0x2225, "double vertical line", true),
        (0x2212, 0xFF0D, "minus sign", true),
        (0x00A2, 0xFFE0, "cent sign", true),
        (0x00A3, 0xFFE1, "pound sign", true),
        (0x00AC, 0xFFE2, "not sign", true),
        (0x2014, 0x2015, "dash", false),
    ];

    /// <inheritdoc />
    public string Id => "SSGC004";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        var first = new Dictionary<int, int>();
        foreach (var (character, line, column) in SourceCharacters.Of(document))
        {
            foreach (var (jis, windows, name, hasFamily) in Pairs)
            {
                if ((character.Value != jis && character.Value != windows) || report.IsOff(line))
                {
                    continue;
                }

                var other = new Rune(character.Value == jis ? windows : jis);
                if (preferred is { } family && hasFamily)
                {
                    if (character.Value != (family == CharacterFamily.Jis ? jis : windows))
                    {
                        report.Add(line, column, $"The {name} is written as {SourceCharacters.Name(character)}. The sources keep to {SourceCharacters.Name(other)}.");
                    }
                }
                else if (first.TryGetValue(other.Value, out var otherLine))
                {
                    report.Add(line, column, $"The {name} is written as {SourceCharacters.Name(character)} here and as {SourceCharacters.Name(other)} on line {otherLine}. Keep to one.");
                }

                first.TryAdd(character.Value, line);
            }
        }
    }
}
