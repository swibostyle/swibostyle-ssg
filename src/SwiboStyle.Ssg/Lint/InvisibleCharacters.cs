using System.Globalization;
using System.Text;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds characters that cannot be seen and that reading systems handle differently: control characters, format
/// characters such as the zero width space and the direction marks, and spaces other than the plain, no-break and
/// ideographic ones.
/// </summary>
/// <param name="allowed">Code points to let through besides the zero width joiner and non-joiner.</param>
public sealed class InvisibleCharacters(params int[] allowed) : ISourceRule
{
    private readonly HashSet<int> _allowed = [0x200C, 0x200D, .. allowed];

    /// <inheritdoc />
    public string Id => "SSGC003";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var (character, line, column) in SourceCharacters.Of(document))
        {
            if (_allowed.Contains(character.Value))
            {
                continue;
            }

            var kind = Rune.GetUnicodeCategory(character) switch
            {
                UnicodeCategory.Control when character.Value is not ('\t' or '\n' or '\r') => "a control character",
                UnicodeCategory.Format when character.Value is not 0x00AD and not (>= 0xE0020 and <= 0xE007F) => "a format character, which cannot be seen",
                UnicodeCategory.SpaceSeparator when character.Value is not (0x0020 or 0x00A0 or 0x3000) => "a space other than the plain, no-break and ideographic spaces",
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => "a line or paragraph separator",
                _ => null,
            };
            if (kind is not null)
            {
                report.Add(line, column, $"{SourceCharacters.CodePoint(character)} is {kind}. Reading systems do not agree on it; take it out or write what was meant.");
            }
        }
    }
}
