using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.Tests;

/// <summary>
/// Ghostscript is not on every machine that runs these tests, so a small script stands in for it: it writes its
/// arguments, and the file of marks it was given, to the file named by <c>-sOutputFile=</c>. One test runs the
/// real program where it is installed.
/// </summary>
public sealed class BookPdfPressTests : IDisposable
{
    private const string StandIn = """
        out=""; marks=""
        for a in "$@"; do
          case "$a" in -sOutputFile=*) out="${a#-sOutputFile=}";; *.ps) marks="$a";; esac
        done
        printf '%s\n' "$@" > "$out"
        [ -n "$marks" ] && cat "$marks" >> "$out"
        exit 0
        """;

    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-press-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Pdf => Path.Combine(_directory, "book.pdf");

    private string Press => Path.Combine(_directory, "out", "book-press.pdf");

    [Fact]
    public async Task AsksForPdfX1aInProcessInksWithOutlinedFontsByDefault()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(Pdf, "pdf");

        await BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Tools = new BookPdfTools { Ghostscript = ["sh", Script(StandIn), "first"] } });

        var lines = File.ReadAllLines(Press);
        Assert.Equal(
            [
                "first", "-dBATCH", "-dNOPAUSE", "-dQUIET", "-dSAFER", "-sDEVICE=pdfwrite", "-dPDFSETTINGS=/prepress",
                "-sColorConversionStrategy=CMYK", "-sProcessColorModel=DeviceCMYK", "-dNoOutputFonts", "-dPDFX", "-dCompatibilityLevel=1.3",
                $"-sOutputFile={Press}",
            ],
            lines[..13]);
        Assert.EndsWith("pdfx.ps", lines[13], StringComparison.Ordinal);
        Assert.Equal(Pdf, lines[14]);
        Assert.Equal(
            [
                "%!",
                "[ /Title (book-press) /Trapped /False /GTS_PDFXVersion (PDF/X-1a:2001) /GTS_PDFXConformance (PDF/X-1a:2001) /DOCINFO pdfmark",
                "[ /_objdef {SwiboOutputIntent} /type /dict /OBJ pdfmark",
                "[ {SwiboOutputIntent} << /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier (JC200103) /RegistryName (http://www.color.org) /Info (JC200103) >> /PUT pdfmark",
                "[ {Catalog} << /OutputIntents [ {SwiboOutputIntent} ] >> /PUT pdfmark",
            ],
            lines[15..]);
        Assert.False(File.Exists(lines[13]));
    }

    [Fact]
    public async Task PassesTheChoicesOnAndEmbedsTheProfileThatIsGiven()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(Pdf, "pdf");
        var profile = Path.Combine(_directory, "press (1).icc");
        File.WriteAllText(profile, "icc");
        var options = new BookPdfPressOptions
        {
            Tools = new BookPdfTools { Ghostscript = ["sh", Script(StandIn)] },
            IccProfile = profile,
            OutputCondition = "Our press (matte)",
            Arguments = ["-dDetectDuplicateImages=true"],
        };

        await BookPdfPress.WriteAsync(Pdf, Press, options);

        var text = File.ReadAllText(Press);
        Assert.Contains($"--permit-file-read={profile}\n-sOutputICCProfile={profile}\n", text, StringComparison.Ordinal);
        Assert.Contains("-dDetectDuplicateImages=true\n-sOutputFile=", text, StringComparison.Ordinal);
        Assert.Contains("[ {SwiboProfile} << /N 4 >> /PUT pdfmark", text, StringComparison.Ordinal);
        Assert.Contains($"[ {{SwiboProfile}} <{Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(profile))}> (r) file /PUT pdfmark", text, StringComparison.Ordinal);
        var condition = Convert.ToHexString([0xFE, 0xFF, .. System.Text.Encoding.BigEndianUnicode.GetBytes("Our press (matte)")]);
        Assert.Contains($"/OutputConditionIdentifier <{condition}> /RegistryName", text, StringComparison.Ordinal);
        Assert.Contains("/DestOutputProfile {SwiboProfile} >> /PUT pdfmark", text, StringComparison.Ordinal);

        await BookPdfPress.WriteAsync(Pdf, Press, options with { Colors = BookPdfPressColors.Gray, OutlineFonts = false, PdfX = false, IccProfile = null, Arguments = [] });

        Assert.Equal(
            ["-dBATCH", "-dNOPAUSE", "-dQUIET", "-dSAFER", "-sDEVICE=pdfwrite", "-dPDFSETTINGS=/prepress", "-sColorConversionStrategy=Gray", "-sProcessColorModel=DeviceGray", $"-sOutputFile={Press}", Pdf],
            File.ReadAllLines(Press));
    }

    [Fact]
    public async Task WritesPathsTheWayTheLinuxSideSeesThemWhenRunThroughWsl()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(Pdf, "pdf");
        var wsl = Path.Combine(_directory, "wsl");
        File.WriteAllText(wsl, "#!/bin/sh\nprintf '%s\\n' \"$@\" > \"$SWIBO_TEST_OUT\"\nexit 3\n");
        File.SetUnixFileMode(wsl, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var seen = Path.Combine(_directory, "seen.txt");
        Environment.SetEnvironmentVariable("SWIBO_TEST_OUT", seen);
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Tools = new BookPdfTools { Ghostscript = [wsl, "gs"] }, PdfX = false }));
        }
        finally
        {
            Environment.SetEnvironmentVariable("SWIBO_TEST_OUT", null);
        }

        var lines = File.ReadAllLines(seen);
        Assert.Equal("gs", lines[0]);
        Assert.DoesNotContain(lines, line => line.Contains('\\'));
        Assert.Equal(Pdf.Replace('\\', '/'), lines[^1]);
    }

    [Fact]
    public async Task SaysWhatWentWrong()
    {
        File.WriteAllText(Pdf, "pdf");

        var same = await Assert.ThrowsAsync<ArgumentException>(() => BookPdfPress.WriteAsync(Pdf, Path.Combine(_directory, ".", "book.pdf")));
        Assert.StartsWith("The result would be written over the PDF it is made of", same.Message, StringComparison.Ordinal);
        var rgb = await Assert.ThrowsAsync<ArgumentException>(() => BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Colors = BookPdfPressColors.Unchanged }));
        Assert.StartsWith("PDF/X-1a has no RGB", rgb.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<FileNotFoundException>(() => BookPdfPress.WriteAsync(Path.Combine(_directory, "none.pdf"), Press));
        await Assert.ThrowsAsync<FileNotFoundException>(() => BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { IccProfile = Path.Combine(_directory, "none.icc") }));

        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Tools = new BookPdfTools { Ghostscript = ["swibo-no-such-program"] } }));
        Assert.StartsWith("Could not start 'swibo-no-such-program' to convert the PDF:", missing.Message, StringComparison.Ordinal);
        Assert.Contains("BookPdfTools.Ghostscript", missing.Message, StringComparison.Ordinal);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Tools = new BookPdfTools { Ghostscript = ["sh", Script("echo 'no such device' >&2; exit 2")] } }));
        Assert.Equal($"Ghostscript ended with code 2 and the PDF was not converted.{Environment.NewLine}no such device", failed.Message);
        var nothing = await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Tools = new BookPdfTools { Ghostscript = ["sh", Script("exit 0")] } }));
        Assert.StartsWith($"Ghostscript ended without an error, and '{Press}' was not written.", nothing.Message, StringComparison.Ordinal);
        var late = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Tools = new BookPdfTools { Ghostscript = ["sh", Script("sleep 30")] }, Timeout = TimeSpan.FromMilliseconds(300) }));
        Assert.StartsWith("Converting the PDF took longer than 00:00:00.3000000 and was stopped.", late.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRealProgramWritesAFileWithoutRgbAndWithoutFonts()
    {
        var ghostscript = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(directory => Path.Combine(directory, "gs")).FirstOrDefault(File.Exists);
        if (ghostscript is null)
        {
            return;
        }

        var resources = "<< /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>";
        File.WriteAllBytes(Pdf, PdfSample.WithPages(resources, "1 0 0 rg 10 10 50 50 re f BT /F1 12 Tf 20 100 Td (Hello) Tj ET").ToBytes());
        Assert.Equal([BookPdfChecker.FontNotEmbedded, BookPdfChecker.RgbColor], BookPdfChecker.Check(Pdf, rgb: true).Select(found => found.Id));

        await BookPdfPress.WriteAsync(Pdf, Press, new BookPdfPressOptions { Tools = new BookPdfTools { Ghostscript = [ghostscript] } });

        Assert.Empty(BookPdfChecker.Check(Press, rgb: true));
        var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Press));
        Assert.StartsWith("%PDF-1.3", text, StringComparison.Ordinal);
        Assert.Contains("PDF/X-1a:2001", text, StringComparison.Ordinal);
        Assert.Contains("JC200103", text, StringComparison.Ordinal);
    }

    private string Script(string body)
    {
        var script = Path.Combine(_directory, $"script-{Guid.NewGuid():N}.sh");
        File.WriteAllText(script, body + "\n");
        return script;
    }
}
