namespace SwiboStyle.Ssg.Samples.Book;

/// <summary>
/// What differs from machine to machine when the PDF is made: the section <c>Pdf</c> of the settings.
/// What belongs to the book (its size, its marks, its colours) is not here; <c>Program.cs</c> says that.
/// </summary>
public sealed class PdfSettings
{
    /// <summary>The browser that lays the book out, when it is not in a usual place.</summary>
    public string? Browser { get; set; }

    /// <summary>More arguments for the browser, such as <c>--no-sandbox</c> in a container.</summary>
    public string[] BrowserArguments { get; set; } = [];

    /// <summary>Where the fetched viewer is kept, when not under the application data of the user.</summary>
    public string? ViewerCache { get; set; }

    /// <summary>How Ghostscript is run when it is not <c>gs</c>, such as <c>wsl</c> and <c>gs</c>.</summary>
    public string[] Ghostscript { get; set; } = [];
}
