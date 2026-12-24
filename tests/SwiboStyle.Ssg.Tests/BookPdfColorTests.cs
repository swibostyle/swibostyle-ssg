using System.Text.RegularExpressions;
using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.Tests;

public sealed class BookPdfColorTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-pdfcolor-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Pdf => Path.Combine(_directory, "book.pdf");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacesListedRgbColoursWithProcessInksAndLeavesTheRest(bool packed)
    {
        var original = PdfSample.WithPages("<< >>", "0 0 0 rg 0 0 9 9 re f\n1 0 0 RG 0 0 m 9 9 l S\n.2 .4 .6 rg 1 1 2 2 re f", "0 0 0 RG 0 0 m 1 1 l S").ToBytes(packed);
        File.WriteAllBytes(Pdf, original);

        var replaced = BookPdf.ReplaceColors(Pdf, new Dictionary<string, BookPdfColor>
        {
            ["#000"] = BookPdfColor.BlackOnly,
            ["#FF0000"] = BookPdfColor.Cmyk(0, 1, 0.9, 0),
        });

        Assert.Equal(3, replaced);
        var file = File.ReadAllBytes(Pdf);
        Assert.Equal(original, file[..original.Length]);
        var added = PdfSample.Added(file, original.Length);
        Assert.Contains("0 0 0 1 k 0 0 9 9 re f\n0 1 0.9 0 K 0 0 m 9 9 l S\n.2 .4 .6 rg 1 1 2 2 re f", added, StringComparison.Ordinal);
        Assert.Contains("0 0 0 1 K 0 0 m 1 1 l S", added, StringComparison.Ordinal);
        Assert.Equal(
            [$"{Pdf}: warning SSG304: The RGB colour #336699 is used for fills or strokes (page 1). Say what it is in print with BookPdfOptions.Colors."],
            BookPdfChecker.Check(Pdf, rgb: true).Select(one => one.ToString()));
    }

    [Fact]
    public void ReportsEveryRgbColourAndRgbImagesOnlyWhenAsked()
    {
        var sample = new PdfSample();
        sample.Add("<< /Type /Catalog /Pages 2 0 R >>");
        sample.Add("<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] /MediaBox [0 0 10 10] >>");
        sample.Add("<< /Type /Page /Parent 2 0 R /Contents 5 0 R /Resources << /XObject << /Im1 6 0 R /Im2 7 0 R >> >> >>");
        sample.Add("<< /Type /Page /Parent 2 0 R /Contents [5 0 R 8 0 R] /Resources << >> >>");
        sample.Add("<< /Length 9 >>", "1 1 1 rg\n");
        sample.Add("<< /Type /XObject /Subtype /Image /ColorSpace [/ICCBased 9 0 R] /Width 1 /Height 1 /BitsPerComponent 8 /Length 3 >>", "abc");
        sample.Add("<< /Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 1 /Height 1 /BitsPerComponent 8 /Length 1 >>", "a");
        sample.Add("<< /Length 18 >>", "0.5 0.5 0.5 RG\n");
        sample.Add("<< /N 3 /Length 0 >>", "");
        File.WriteAllBytes(Pdf, sample.ToBytes());

        Assert.Empty(BookPdfChecker.Check(Pdf));
        Assert.Equal(
            [
                "SSG304 The RGB colour #ffffff is used for fills or strokes (pages 1-2).",
                "SSG304 The RGB colour #808080 is used for fills or strokes (page 2).",
                "SSG305 An image is in RGB (page 1).",
            ],
            BookPdfChecker.Check(Pdf, rgb: true).Select(one => $"{one.Id} {one.Message[..(one.Message.IndexOf(')') + 2)]}"));
    }

    [Fact]
    public void GivesSpotInksAndTheRegistrationColourAColourSpaceWhereTheyAreUsed()
    {
        var sample = new PdfSample();
        sample.Add("<< /Type /Catalog /Pages 2 0 R >>");
        sample.Add("<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] /MediaBox [0 0 10 10] /Resources 9 0 R >>");
        sample.Add("<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>");
        sample.Add("<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /ColorSpace << /Mine /DeviceGray >> /XObject << /Fm 7 0 R /Bare 8 0 R >> /Font << /T 10 0 R >> >> >>");
        sample.Add("<< /Length 30 >>", ".0039 .0039 .0039 RG 0 0 m 1 1 l S");
        sample.Add("<< /Length 20 >>", "/Fm Do /Bare Do 0 1 0 rg");
        sample.Add("<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /ExtGState << >> >> /Length 10 >>", "1 0 0 rg f");
        sample.Add("<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Length 10 >>", "1 0 0 RG S");
        sample.Add("<< /ProcSet [/PDF] >>");
        sample.Add("<< /Type /Font /Subtype /Type3 /CharProcs << /a 11 0 R >> /Resources << >> >>");
        sample.Add("<< /Length 10 >>", "1 0 0 rg f");
        var original = sample.ToBytes();
        File.WriteAllBytes(Pdf, original);

        var replaced = BookPdf.ReplaceColors(Pdf, new Dictionary<string, BookPdfColor>
        {
            ["#010101"] = BookPdfColor.Registration,
            ["#ff0000"] = BookPdfColor.SpotInk("Signal Red", 0, 1, 1, 0),
        });

        Assert.Equal(4, replaced);
        var added = PdfSample.Added(File.ReadAllBytes(Pdf), original.Length);
        var all = Regex.Match(added, @"(\d+) 0 obj\n\[/Separation /All ").Groups[1].Value;
        var red = Regex.Match(added, @"(\d+) 0 obj\n\[/Separation /Signal#20Red ").Groups[1].Value;
        Assert.Contains($"/SwiboInk{all} CS 1 SCN 0 0 m 1 1 l S", added, StringComparison.Ordinal);
        Assert.Contains($"/SwiboInk{red} cs 1 scn f", added, StringComparison.Ordinal);
        Assert.Contains($"/SwiboInk{red} CS 1 SCN S", added, StringComparison.Ordinal);
        Assert.Contains("[/Separation /All /DeviceCMYK <</FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [1 1 1 1] /N 1 >>]", added, StringComparison.Ordinal);
        Assert.Contains("[/Separation /Signal#20Red /DeviceCMYK <</FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 1 1 0] /N 1 >>]", added, StringComparison.Ordinal);

        // The resources shared through the page tree get the registration colour, for the page that inherits them.
        Assert.Matches($@"9 0 obj\n<</ProcSet \[/PDF\] /ColorSpace <</SwiboInk{all} {all} 0 R >> >>", added);
        // The form with resources of its own gets the ink there, next to what it had.
        Assert.Matches($@"7 0 obj\n<<[^\n]*/Resources <</ExtGState <<>> /ColorSpace <</SwiboInk{red} {red} 0 R >> >>", added);
        // The form without resources uses those of the page it is drawn on, and so does not get any.
        Assert.Matches($@"4 0 obj\n<<[^\n]*/ColorSpace <</Mine /DeviceGray /SwiboInk{red} {red} 0 R >>", added);
        Assert.DoesNotMatch(@"8 0 obj\n<<[^\n]*/Resources", added);
        // The glyphs of the Type 3 font have the font's resources.
        Assert.Matches($@"10 0 obj\n<<[^\n]*/Resources <</ColorSpace <</SwiboInk{red} {red} 0 R >> >>", added);
        Assert.Equal(["#00ff00"], BookPdfChecker.Check(Pdf, rgb: true).Where(one => one.Id == BookPdfChecker.RgbColor).Select(one => one.Message[15..22]));
    }

    [Fact]
    public void LeavesTheFileAloneWhenNoListedColourIsInIt()
    {
        var original = PdfSample.WithPages("<< >>", "BI /W 1 /H 1 /BPC 8 /CS /G ID 0 0 0 rg EI\n0 0 1 rg f").ToBytes();
        File.WriteAllBytes(Pdf, original);
        var written = File.GetLastWriteTimeUtc(Pdf);

        Assert.Equal(0, BookPdf.ReplaceColors(Pdf, new Dictionary<string, BookPdfColor> { ["#000000"] = BookPdfColor.BlackOnly }));

        Assert.Equal(original, File.ReadAllBytes(Pdf));
        Assert.Equal(written, File.GetLastWriteTimeUtc(Pdf));
    }

    [Fact]
    public void AFileThatWasChangedCanBeChangedAgain()
    {
        File.WriteAllBytes(Pdf, PdfSample.WithPages("<< >>", "0 0 0 rg f 0 0 1 rg f").ToBytes(packed: true));

        Assert.Equal(1, BookPdf.ReplaceColors(Pdf, new Dictionary<string, BookPdfColor> { ["#000000"] = BookPdfColor.Registration }));
        var once = File.ReadAllBytes(Pdf);
        Assert.Equal(1, BookPdf.ReplaceColors(Pdf, new Dictionary<string, BookPdfColor> { ["#0000ff"] = BookPdfColor.SpotInk("Blue", 1, 1, 0, 0) }));

        var added = PdfSample.Added(File.ReadAllBytes(Pdf), once.Length);
        Assert.Matches(@"/SwiboInk(\d+) cs 1 scn f /SwiboInk(?!\1 )\d+ cs 1 scn f", added);
        Assert.Empty(BookPdfChecker.Check(Pdf, rgb: true));
    }

    [Fact]
    public void RefusesColoursAndFilesThatMakeNoSense()
    {
        File.WriteAllText(Pdf, "not a pdf");

        Assert.StartsWith("'red' is not an RGB colour.", Assert.Throws<ArgumentException>(() => BookPdf.ReplaceColors(Pdf, new Dictionary<string, BookPdfColor> { ["red"] = BookPdfColor.BlackOnly })).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => BookPdfColor.Cmyk(0, 0, 0, 1.5));
        Assert.Throws<ArgumentException>(() => BookPdfColor.SpotInk("All", 0, 0, 0, 1));
        Assert.StartsWith($"'{Pdf}' cannot be read as a PDF:", Assert.Throws<InvalidOperationException>(() => BookPdf.ReplaceColors(Pdf, new Dictionary<string, BookPdfColor> { ["#000"] = BookPdfColor.BlackOnly })).Message, StringComparison.Ordinal);
    }
}
