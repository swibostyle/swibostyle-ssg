using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.Tests;

public sealed class BookPdfCheckerTests : IDisposable
{
    private const string Fonts = """
        << /Font <<
          /F1 << /Type /Font /Subtype /Type3 /FontDescriptor << /Type /FontDescriptor /FontName /ABCDEF+Hand >> >>
          /F2 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>
          /F3 << /Type /Font /Subtype /TrueType /BaseFont /Body /FontDescriptor << /FontName /Body /FontFile2 90 0 R >> >>
          /F4 << /Type /Font /Subtype /Type0 /BaseFont /Mincho /DescendantFonts [ << /Subtype /CIDFontType2 /FontDescriptor << /FontName /Mincho /FontFile2 91 0 R >> >> ] >>
          /F5 << /Type /Font /Subtype /Type0 /BaseFont /Gothic /DescendantFonts [ << /Subtype /CIDFontType2 /FontDescriptor << /FontName /Gothic >> >> ] >>
        >> >>
        """;

    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-pdfcheck-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReportsType3AndUnembeddedFontsWithTheirPages(bool packed)
    {
        var file = Write(PdfSample.WithPages(Fonts, "BT ET", "BT ET", "BT ET").ToBytes(packed));

        var found = BookPdfChecker.Check(file);

        Assert.Equal(
            [
                $"{file}: warning SSG302: The font 'Hand' is a Type 3 font (pages 1-3). Some printers refuse such a file. Use a font the browser can embed as outlines, or turn the glyphs into outlines before sending it.",
                $"{file}: warning SSG303: The font 'Helvetica' is not embedded (pages 1-3). Where the file is printed, another font may take its place.",
                $"{file}: warning SSG303: The font 'Gothic' is not embedded (pages 1-3). Where the file is printed, another font may take its place.",
            ],
            found.Select(one => one.ToString()));
    }

    [Fact]
    public void FindsFontsOfFormsAndNamesThePagesThatUseThem()
    {
        var sample = new PdfSample();
        sample.Add("<< /Type /Catalog /Pages 2 0 R >>");
        sample.Add("<< /Type /Pages /Count 3 /Kids [3 0 R 4 0 R 5 0 R] /MediaBox [0 0 10 10] >>");
        sample.Add("<< /Type /Page /Parent 2 0 R /Resources << /XObject << /X1 6 0 R >> >> >>");
        sample.Add("<< /Type /Page /Parent 2 0 R /Resources << >> >>");
        sample.Add("<< /Type /Page /Parent 2 0 R /Resources << /XObject << /X1 6 0 R >> >> >>");
        sample.Add("<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /Font << /F1 7 0 R >> /XObject << /Self 6 0 R >> >> /Length 0 >>", "");
        sample.Add("<< /Type /Font /Subtype /Type3 /Name /Drawn >>");

        var found = BookPdfChecker.Check(Write(sample.ToBytes()));

        var only = Assert.Single(found);
        Assert.Equal(BookPdfChecker.Type3Font, only.Id);
        Assert.StartsWith("The font 'Drawn' is a Type 3 font (pages 1, 3).", only.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FindsNothingInAFileWhoseFontsAreEmbedded()
    {
        var resources = "<< /Font << /F3 << /Type /Font /Subtype /TrueType /BaseFont /Body /FontDescriptor << /FontName /Body /FontFile2 90 0 R >> >> >> >>";

        Assert.Empty(BookPdfChecker.Check(Write(PdfSample.WithPages(resources, "BT ET").ToBytes())));
    }

    [Fact]
    public void SaysSoWhenTheFileIsNotAPdf()
    {
        var notPdf = Write("PK not a pdf"u8.ToArray());
        var encrypted = Write(System.Text.Encoding.Latin1.GetBytes(
            "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\nxref\n0 2\n0000000000 65535 f \n0000000009 00000 n \ntrailer\n<< /Size 2 /Root 1 0 R /Encrypt << >> >>\nstartxref\n45\n%%EOF\n"), "locked.pdf");

        Assert.Equal(
            $"{notPdf}: warning SSG301: The file cannot be read as a PDF: The file is not a PDF: it lacks the header or the pointer to its cross-reference data.",
            Assert.Single(BookPdfChecker.Check(notPdf)).ToString());
        Assert.EndsWith("The file is encrypted.", Assert.Single(BookPdfChecker.Check(encrypted)).Message, StringComparison.Ordinal);
        Assert.Equal(BookPdfChecker.Unreadable, Assert.Single(BookPdfChecker.Check(Path.Combine(_directory, "missing.pdf"))).Id);
    }

    private string Write(byte[] bytes, string name = "book.pdf")
    {
        var file = Path.Combine(_directory, name);
        File.WriteAllBytes(file, bytes);
        return file;
    }
}
