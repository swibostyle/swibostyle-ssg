namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Decides which runs of text a book shows as images, and draws them. Reading systems do not all draw every character:
/// emoji, and a letter with a mark that has no single code point of its own, come out as blanks or apart.
/// A book that sets <see cref="EpubBook.TextImages"/> has such runs replaced with <c>img</c> elements.
/// </summary>
public interface ITextImages
{
    /// <summary>Finds the runs of <paramref name="text"/> to show as images, in order and without overlap.</summary>
    IReadOnlyList<TextImageRun> Find(string text);

    /// <summary>Draws one run that <see cref="Find"/> returned.</summary>
    TextImage Draw(string run);
}

/// <summary>A run of text to show as an image.</summary>
/// <param name="Start">The index of its first character.</param>
/// <param name="Length">Its length in characters.</param>
public readonly record struct TextImageRun(int Start, int Length);

/// <summary>The image of a run of text.</summary>
/// <param name="Png">The image, as a PNG file.</param>
/// <param name="Class">The class of the <c>img</c> element, by which the style sheet of the book sizes and places it.</param>
public sealed record TextImage(byte[] Png, string Class)
{
    /// <summary>
    /// What stands for the image when it is not seen: what a reading system reads aloud. The run itself when
    /// omitted, which suits a character a reader's voice knows; a reading suits one it does not.
    /// </summary>
    public string? Alt { get; init; }
}
