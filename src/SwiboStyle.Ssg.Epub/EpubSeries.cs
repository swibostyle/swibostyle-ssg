namespace SwiboStyle.Ssg.Epub;

/// <summary>The series a book is a volume of.</summary>
/// <param name="Name">The name of the series.</param>
public sealed record EpubSeries(string Name)
{
    /// <summary>The place of the book in the series, such as <c>2</c> or <c>2.5</c>. Not written when omitted.</summary>
    public decimal? Position { get; init; }

    /// <summary>The form of the name a catalogue sorts by.</summary>
    public string? FileAs { get; init; }
}
