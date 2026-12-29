using System.Text;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds text that Normalization Form C would change: a letter and a combining mark where one character exists
/// (か and U+3099 for が, as file names on some systems are written), and compatibility characters that normalization
/// replaces with another. Searching and line breaking treat the two spellings differently.
/// </summary>
/// <remarks>It looks at a character and the one after it, so it does not find marks written in an order normalization would change.</remarks>
public sealed class UnnormalizedText : ISourceRule
{
    private static readonly Dictionary<int, int> Singletons = CharacterData.Singletons.ToDictionary(pair => pair.Character, pair => pair.Replacement);

    private static readonly Dictionary<(int, int), int> Compositions = CharacterData.Compositions.ToDictionary(entry => (entry.First, entry.Second), entry => entry.Composed);

    /// <inheritdoc />
    public string Id => "SSGC005";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        (Rune Character, int Line, int Column)? previous = null;
        foreach (var current in SourceCharacters.Of(document))
        {
            var (character, line, column) = current;
            if (Singletons.TryGetValue(character.Value, out var replacement))
            {
                report.Add(line, column, $"{SourceCharacters.Name(character)} is a compatibility character that normalization replaces with {SourceCharacters.Name(new Rune(replacement))}. Write the one that is meant, or turn the rule off for it.");
            }
            else if (previous is var (first, firstLine, firstColumn) && Compositions.TryGetValue((first.Value, character.Value), out var composed))
            {
                report.Add(firstLine, firstColumn, $"'{first}{character}' is written as {SourceCharacters.CodePoint(first)} {SourceCharacters.CodePoint(character)}. Write it composed, as {SourceCharacters.CodePoint(new Rune(composed))}.");
            }

            previous = current;
        }
    }
}
