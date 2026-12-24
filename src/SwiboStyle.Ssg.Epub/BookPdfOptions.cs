namespace SwiboStyle.Ssg.Epub;

/// <summary>How <see cref="BookPdf"/> lays a book out and prints it.</summary>
public sealed record BookPdfOptions
{
    /// <summary>
    /// The browser that lays the book out, as the path of its program or a name on the search path.
    /// It has to speak the DevTools protocol (Chrome, Chromium, Edge). When omitted, the usual names and
    /// places are tried. Where it is differs from machine to machine, so a book reads it from its own settings.
    /// </summary>
    public string? Browser { get; init; }

    /// <summary>
    /// More arguments for the browser, such as <c>--no-sandbox</c> where the browser cannot start its sandbox.
    /// </summary>
    public IReadOnlyList<string> BrowserArguments { get; init; } = [];

    /// <summary>
    /// The directory that holds the Vivliostyle viewer (the one with its <c>index.html</c>).
    /// When omitted, <see cref="BookPdfViewer"/> provides it, fetching it once.
    /// </summary>
    public string? ViewerDirectory { get; init; }

    /// <summary>
    /// Where a fetched viewer is kept, when <see cref="ViewerDirectory"/> names none.
    /// When omitted, it is kept under the local application data of the user.
    /// </summary>
    public string? ViewerCache { get; init; }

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

    /// <summary>How long the whole run may take before it is stopped.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);
}
