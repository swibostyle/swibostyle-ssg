namespace SwiboStyle.Ssg.Epub;

/// <summary>A person or a body credited by a book, with what a catalogue needs to list them.</summary>
/// <param name="Name">The name as it is shown.</param>
/// <remarks>A name alone converts to a creator, so <c>Authors = ["A. Writer"]</c> still reads as a list of names.</remarks>
public sealed record EpubCreator(string Name)
{
    /// <summary>
    /// What they did, as a MARC relator code of three letters: <c>aut</c> (author), <c>ill</c> (illustrator),
    /// <c>edt</c> (editor), <c>trl</c> (translator) and so on. Nothing is written when omitted.
    /// </summary>
    public string? Role { get; init; }

    /// <summary>
    /// The form of the name a catalogue sorts by: <c>Writer, A.</c>, or the reading of a name written in kanji.
    /// </summary>
    public string? FileAs { get; init; }

    /// <summary>Makes a creator of a name alone.</summary>
    public static implicit operator EpubCreator(string name) => new(name);
}
