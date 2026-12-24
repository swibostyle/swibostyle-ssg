using System.Globalization;
using SwiboStyle.Ssg.Epub.Pdf;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Looks at a written PDF for what a printer may refuse: fonts that are drawn as Type 3 procedures, and fonts
/// that are named and not embedded.
/// </summary>
/// <remarks>
/// It only reads the file and needs nothing but this library. A browser writes a Type 3 font for glyphs it cannot
/// embed as outlines (bitmap or colour glyphs, synthesized bold or oblique, fonts that do not allow embedding);
/// the remedy is another font, or turning the glyphs into outlines with an outside tool.
/// </remarks>
public static class BookPdfChecker
{
    /// <summary>The file cannot be read as a PDF.</summary>
    public const string Unreadable = "SSG301";

    /// <summary>A font is a Type 3 font.</summary>
    public const string Type3Font = "SSG302";

    /// <summary>A font is not embedded in the file.</summary>
    public const string FontNotEmbedded = "SSG303";

    /// <summary>A fill or a stroke is set to an RGB colour. Reported only when asked for.</summary>
    public const string RgbColor = "SSG304";

    /// <summary>An image is in RGB. Reported only when asked for.</summary>
    public const string RgbImage = "SSG305";

    /// <summary>Checks a PDF file.</summary>
    /// <param name="pdfFile">The file.</param>
    /// <param name="rgb">
    /// Whether to report what is still RGB: each colour that fills and strokes are set to, and images.
    /// For a file that goes to a press as CMYK; the colours are the ones to list in <see cref="BookPdfOptions.Colors"/>.
    /// </param>
    /// <returns>What was found, one entry for each font and each colour, with the pages that use it.</returns>
    public static IReadOnlyList<SiteDiagnostic> Check(string pdfFile, bool rgb = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(pdfFile);
        try
        {
            var document = PdfDocument.Open(pdfFile);
            var images = new SortedSet<int>();
            var found = Fonts(document, rgb ? images : null).Select(font => font.Type3
                ? Found(Type3Font, $"The font '{font.Name}' is a Type 3 font ({Pages(font.Pages)}). Some printers refuse such a file. Use a font the browser can embed as outlines, or turn the glyphs into outlines before sending it.")
                : Found(FontNotEmbedded, $"The font '{font.Name}' is not embedded ({Pages(font.Pages)}). Where the file is printed, another font may take its place.")).ToList();
            if (rgb)
            {
                found.AddRange(PdfInks.Run(document).Remaining.Select(color =>
                    Found(RgbColor, $"The RGB colour {color.Color} is used for fills or strokes ({Pages(color.Pages)}). Say what it is in print with BookPdfOptions.Colors.")));
                if (images.Count > 0)
                {
                    found.Add(Found(RgbImage, $"An image is in RGB ({Pages(images)}). Colours of images are not replaced; convert the image before it goes into the book, or the whole file afterwards."));
                }
            }

            return found;
        }
        catch (Exception unreadable) when (unreadable is PdfFormatException or IOException or UnauthorizedAccessException)
        {
            return [Found(Unreadable, $"The file cannot be read as a PDF: {unreadable.Message}")];
        }

        SiteDiagnostic Found(string id, string message) => new(id, DiagnosticSeverity.Warning, message) { File = pdfFile };
    }

    private static List<(string Name, bool Type3, SortedSet<int> Pages)> Fonts(PdfDocument document, SortedSet<int>? rgbImages)
    {
        var found = new Dictionary<(string, bool), SortedSet<int>>();
        var order = new List<(string, bool)>();
        var number = 0;
        foreach (var (page, _, inherited) in document.Pages())
        {
            number++;
            Look(document.Dictionary(page["Resources"] ?? inherited["Resources"]), [], 0);
        }

        return [.. order.Select(key => (key.Item1, key.Item2, found[key]))];

        void Look(PdfDictionary? resources, HashSet<object> visited, int depth)
        {
            if (resources is null || depth > 16 || !visited.Add(resources))
            {
                return;
            }

            if (document.Dictionary(resources["Font"]) is { } fonts)
            {
                foreach (var key in fonts.Keys)
                {
                    if (document.Dictionary(fonts[key]) is { } font && Problem(document, font) is { } problem)
                    {
                        if (!found.TryGetValue(problem, out var pages))
                        {
                            found[problem] = pages = [];
                            order.Add(problem);
                        }

                        pages.Add(number);
                    }
                }
            }

            foreach (var kind in (string[])["XObject", "Pattern"])
            {
                if (document.Dictionary(resources[kind]) is { } nested)
                {
                    foreach (var key in nested.Keys)
                    {
                        if (document.Dictionary(nested[key]) is not { } inner)
                        {
                            continue;
                        }

                        if (inner.Contains("Resources"))
                        {
                            Look(document.Dictionary(inner["Resources"]), visited, depth + 1);
                        }

                        if (rgbImages is not null && inner.IsName("Subtype", "Image") && IsRgb(document, inner["ColorSpace"], 0))
                        {
                            rgbImages.Add(number);
                        }
                    }
                }
            }
        }
    }

    private static bool IsRgb(PdfDocument document, object? space, int depth) => document.Resolve(space) switch
    {
        PdfName name => name.Value is "DeviceRGB" or "RGB" or "CalRGB",
        List<object?> { Count: > 1 } array when depth < 4 => (array[0] as PdfName)?.Value switch
        {
            "CalRGB" => true,
            "ICCBased" => document.Dictionary(array[1])?["N"] is 3L,
            "Indexed" or "I" => IsRgb(document, array[1], depth + 1),
            _ => false,
        },
        _ => false,
    };

    private static (string Name, bool Type3)? Problem(PdfDocument document, PdfDictionary font)
    {
        font.TryGetName("Subtype", out var subtype);
        var described = subtype == "Type0" && document.Resolve(font["DescendantFonts"]) is List<object?> { Count: > 0 } descendants
            ? document.Dictionary(descendants[0])
            : font;
        var descriptor = document.Dictionary(described?["FontDescriptor"]);
        var name = (descriptor?["FontName"] ?? font["BaseFont"] ?? font["Name"]) is PdfName given ? WithoutSubsetTag(given.Value) : "(unnamed)";
        return subtype == "Type3" ? (name, true)
            : descriptor is not null && (descriptor.Contains("FontFile") || descriptor.Contains("FontFile2") || descriptor.Contains("FontFile3")) ? null
            : (name, false);
    }

    private static string WithoutSubsetTag(string name) =>
        name.Length > 7 && name[6] == '+' && name.AsSpan(0, 6).IndexOfAnyExceptInRange('A', 'Z') < 0 ? name[7..] : name;

    /// <summary>Page numbers as ranges: <c>pages 1-3, 7</c>.</summary>
    private static string Pages(SortedSet<int> pages)
    {
        var ranges = new List<string>();
        int? first = null, last = null;
        foreach (var page in pages)
        {
            if (last is { } previous && page == previous + 1)
            {
                last = page;
                continue;
            }

            Close();
            first = last = page;
        }

        Close();
        return (pages.Count == 1 ? "page " : "pages ") + string.Join(", ", ranges.Take(8)) + (ranges.Count > 8 ? ", …" : "");

        void Close()
        {
            if (first is { } from && last is { } to)
            {
                ranges.Add(from == to ? from.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{from}-{to}"));
            }
        }
    }
}
