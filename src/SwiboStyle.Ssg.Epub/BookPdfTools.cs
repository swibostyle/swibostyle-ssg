namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// The programs of one machine that <see cref="BookPdf"/> and <see cref="BookPdfPress"/> run, and where they keep
/// what they fetch. These differ from machine to machine, not from book to book, so they are kept apart from the
/// other options: a book reads them from its own settings (a section of <c>appsettings.json</c>, say, bound to
/// this type) and hands the same value to both. The library itself reads no settings and no environment variables.
/// </summary>
public sealed record BookPdfTools
{
    /// <summary>
    /// The browser that lays the book out, as the path of its program or a name on the search path.
    /// It has to speak the DevTools protocol (Chrome, Chromium, Edge). When omitted, the usual names and
    /// places are tried.
    /// </summary>
    public string? Browser { get; init; }

    /// <summary>More arguments for the browser, such as <c>--no-sandbox</c> where the browser cannot start its sandbox.</summary>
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
    /// The program that runs Ghostscript, and the arguments that come before its own. When empty, <c>gs</c> is run
    /// (<c>gswin64c</c> on Windows). For a Ghostscript inside WSL it is <c>wsl</c> and <c>gs</c>; when the program
    /// is <c>wsl</c>, the paths handed to it are written the way the Linux side sees them.
    /// </summary>
    public IReadOnlyList<string> Ghostscript { get; init; } = [];
}
