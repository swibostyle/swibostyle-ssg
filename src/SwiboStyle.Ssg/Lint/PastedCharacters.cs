namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds what pasting from a PDF or another application leaves behind: ligatures as one character (U+FB01 for fi),
/// soft hyphens, the replacement character, and private use characters, which mean something else in every font.
/// </summary>
public sealed class PastedCharacters : ISourceRule
{
    private static readonly string[] Ligatures = ["ff", "fi", "fl", "ffi", "ffl", "st", "st"];

    /// <inheritdoc />
    public string Id => "SSGC002";

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var (character, line, column) in SourceCharacters.Of(document))
        {
            var message = character.Value switch
            {
                >= 0xFB00 and <= 0xFB06 => $"{SourceCharacters.Name(character)} is a ligature in one character. Write '{Ligatures[character.Value - 0xFB00]}'.",
                0x00AD => $"{SourceCharacters.CodePoint(character)} is a soft hyphen, which cannot be seen. Take it out.",
                0xFFFD => $"{SourceCharacters.CodePoint(character)} is the replacement character: a character was lost before the text got here.",
                (>= 0xE000 and <= 0xF8FF) or (>= 0xF0000 and <= 0xFFFFD) or (>= 0x100000 and <= 0x10FFFD)
                    => $"{SourceCharacters.CodePoint(character)} is a private use character. It shows as something else, or as nothing, in another font.",
                _ => null,
            };
            if (message is not null)
            {
                report.Add(line, column, message);
            }
        }
    }
}
