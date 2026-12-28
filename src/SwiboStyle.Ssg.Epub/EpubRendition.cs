namespace SwiboStyle.Ssg.Epub;

/// <summary>How reading systems are asked to lay a book out. Each value is written as EPUB names it; an omitted one is not written.</summary>
public sealed record EpubRendition
{
    /// <summary><c>reflowable</c> or <c>pre-paginated</c>.</summary>
    public string? Layout { get; init; }

    /// <summary><c>auto</c>, <c>landscape</c> or <c>portrait</c>.</summary>
    public string? Orientation { get; init; }

    /// <summary><c>auto</c>, <c>none</c>, <c>landscape</c> or <c>both</c>.</summary>
    public string? Spread { get; init; }
}
