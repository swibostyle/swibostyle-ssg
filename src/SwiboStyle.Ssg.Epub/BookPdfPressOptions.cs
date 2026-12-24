namespace SwiboStyle.Ssg.Epub;

/// <summary>What <see cref="BookPdfPress"/> turns the colours of a PDF into.</summary>
public enum BookPdfPressColors
{
    /// <summary>Everything becomes the four process inks; spot inks stay.</summary>
    Cmyk,

    /// <summary>Everything becomes shades of black ink.</summary>
    Gray,

    /// <summary>Colours stay as they are.</summary>
    Unchanged,
}

/// <summary>How <see cref="BookPdfPress"/> runs Ghostscript.</summary>
public sealed record BookPdfPressOptions
{
    /// <summary>
    /// The program that runs Ghostscript, and the arguments that come before its own. When omitted, the environment
    /// variable <c>SWIBO_GHOSTSCRIPT</c> gives it (separated by spaces, such as <c>wsl gs</c>), and without that
    /// <c>gs</c> is run (<c>gswin64c</c> on Windows). When the program is <c>wsl</c>, the paths handed to it are
    /// written the way the Linux side sees them.
    /// </summary>
    public IReadOnlyList<string>? Command { get; init; }

    /// <summary>What the colours become.</summary>
    public BookPdfPressColors Colors { get; init; } = BookPdfPressColors.Cmyk;

    /// <summary>Whether the glyphs of every font become outlines. This also does away with Type 3 fonts.</summary>
    public bool OutlineFonts { get; init; } = true;

    /// <summary>Whether the file is written as PDF/X-1a (PDF 1.3, with an output intent). It needs CMYK or gray.</summary>
    public bool PdfX { get; init; } = true;

    /// <summary>
    /// The printing condition the file is made for, as its name in the registry of the ICC. The default is
    /// Japan Color 2001 Coated.
    /// </summary>
    public string OutputCondition { get; init; } = "JC200103";

    /// <summary>
    /// The ICC profile of that printing condition, as a file. When given, colours are converted with it and it is
    /// embedded as the output intent; when omitted, Ghostscript converts with its own CMYK profile and the output
    /// intent only names the condition.
    /// </summary>
    public string? IccProfile { get; init; }

    /// <summary>How long the run may take before it is stopped.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>More arguments for Ghostscript, passed as they are, before the input.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];
}
