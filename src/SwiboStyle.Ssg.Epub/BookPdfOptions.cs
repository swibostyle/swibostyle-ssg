namespace SwiboStyle.Ssg.Epub;

/// <summary>How <see cref="BookPdf"/> runs the Vivliostyle CLI.</summary>
public sealed record BookPdfOptions
{
    /// <summary>
    /// The program that runs the Vivliostyle CLI, and the arguments that come before its own.
    /// The default fetches and runs the CLI through <c>npx</c>; a project that installs it names it directly
    /// (<c>["vivliostyle"]</c>) or pins a version (<c>["npx", "--yes", "@vivliostyle/cli@11.6.1"]</c>).
    /// </summary>
    public IReadOnlyList<string> Command { get; init; } = ["npx", "--yes", "@vivliostyle/cli"];

    /// <summary>
    /// The page size, as the CLI reads it: a name (<c>A5</c>, <c>JIS-B5</c>) or two lengths (<c>128mm,182mm</c>).
    /// When omitted, the size comes from the stylesheet of the book (<c>@page { size: … }</c>).
    /// </summary>
    public string? Size { get; init; }

    /// <summary>Whether to print crop marks around each page.</summary>
    public bool CropMarks { get; init; }

    /// <summary>The bleed around each page when crop marks are printed, such as <c>3mm</c>.</summary>
    public string? Bleed { get; init; }

    /// <summary>The browser the CLI drives, as the path of its program. When omitted, the CLI uses its own.</summary>
    public string? Browser { get; init; }

    /// <summary>How long the whole run may take before it is stopped.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>More arguments for <c>vivliostyle build</c>, passed as they are, such as <c>--cmyk</c>.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];
}
