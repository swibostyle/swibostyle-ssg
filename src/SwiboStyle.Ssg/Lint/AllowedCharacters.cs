using System.Globalization;
using System.Text;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds characters outside a set, such as what a font holds or what a store is known to show. Each character is
/// reported once for a file, where it first appears, with how many times the file writes it. Lines where a comment
/// turns the rule off are not counted.
/// </summary>
/// <param name="allowed">The characters that pass. Spaces, tabs and line ends always pass.</param>
/// <param name="description">What the set is, to end the sentence "… is not in": for example <c>the font of the body</c>.</param>
/// <param name="id">The identifier, so that a linter can hold the rule once for each set.</param>
public sealed class AllowedCharacters(CharacterSet allowed, string description, string id = "SSGC006") : ISourceRule
{
    private readonly CharacterSet _allowed = allowed ?? throw new ArgumentNullException(nameof(allowed));

    /// <inheritdoc />
    public string Id { get; } = id;

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        var found = new Dictionary<Rune, (int Line, int Column, int Count)>();
        foreach (var (character, line, column) in SourceCharacters.Of(document))
        {
            if (character.Value is ' ' or '\t' or '\n' or '\r' || _allowed.Contains(character) || report.IsOff(line))
            {
                continue;
            }

            found[character] = found.TryGetValue(character, out var seen) ? (seen.Line, seen.Column, seen.Count + 1) : (line, column, 1);
        }

        foreach (var (character, (line, column, count)) in found)
        {
            var times = count == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $" The file writes it {count} times.");
            report.Add(line, column, $"{SourceCharacters.Name(character)} is not in {description}.{times}");
        }
    }
}
