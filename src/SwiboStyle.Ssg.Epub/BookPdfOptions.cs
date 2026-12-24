namespace SwiboStyle.Ssg.Epub;

/// <summary>How <see cref="BookPdf"/> lays a book out and prints it.</summary>
public sealed record BookPdfOptions
{
    /// <summary>The browser and the viewer of this machine. A book reads them from its settings.</summary>
    public BookPdfTools Tools { get; init; } = new();

    /// <summary>
    /// The page size, as CSS writes it: a name (<c>A5</c>, <c>JIS-B5</c>) or two lengths (<c>128mm 182mm</c>).
    /// When omitted, the size comes from the stylesheet of the book (<c>@page { size: … }</c>).
    /// </summary>
    public string? Size { get; init; }

    /// <summary>Whether to print crop marks and register marks around each page.</summary>
    public bool CropMarks { get; init; }

    /// <summary>The bleed around each page, as CSS writes it, such as <c>3mm</c>.</summary>
    public string? Bleed { get; init; }

    /// <summary>
    /// RGB colours of the PDF (<c>#rrggbb</c>) and the print colour each is replaced with. A browser writes every
    /// colour as RGB; this says which of them stand for black ink only, for a fixed mix, for a spot ink, or for
    /// the registration colour. The viewer draws crop marks in <c>#010101</c>, so that they can be told from black.
    /// Colours that are not listed stay as they are.
    /// </summary>
    public IReadOnlyDictionary<string, BookPdfColor> Colors { get; init; } = new Dictionary<string, BookPdfColor>();

    /// <summary>
    /// Whether the PDF gets an outline (bookmarks) of the headings of the book, nested as their levels are.
    /// The browser writes it from the headings it laid out, so a heading that is not shown is not in it.
    /// </summary>
    public bool Outline { get; init; } = true;

    /// <summary>How long the whole run may take before it is stopped.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);
}
