using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.Tests;

/// <summary>
/// The Vivliostyle CLI is not on the machines that run these tests, so a small script stands in for it:
/// it writes the arguments it was given to the file named after <c>--output</c>.
/// </summary>
public sealed class BookPdfTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-pdf-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Epub => Path.Combine(_directory, "book.epub");

    private string Pdf => Path.Combine(_directory, "out", "book.pdf");

    [Fact]
    public async Task RunsTheCommandOnTheBookAndLeavesThePdf()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(Epub, "book");
        var script = Script("""
            out=""; prev=""
            for a in "$@"; do [ "$prev" = "--output" ] && out="$a"; prev="$a"; done
            printf '%s\n' "$@" > "$out"
            """);

        await BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions
        {
            Command = ["sh", script, "first"],
            Size = "128mm,182mm",
            CropMarks = true,
            Bleed = "3mm",
            Browser = "/opt/browser",
            Arguments = ["--cmyk"],
        });

        Assert.Equal(
            ["first", "build", Epub, "--output", Pdf, "--size", "128mm,182mm", "--crop-marks", "--bleed", "3mm", "--executable-browser", "/opt/browser", "--cmyk"],
            File.ReadAllLines(Pdf));
    }

    [Fact]
    public async Task PassesOnlyTheBookAndTheOutputByDefault()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(Epub, "book");
        var script = Script("printf '%s\\n' \"$@\" > \"$4\"");

        await BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Command = ["sh", script] });

        Assert.Equal(["build", Epub, "--output", Pdf], File.ReadAllLines(Pdf));
    }

    [Fact]
    public async Task SaysWhatTheCommandPrintedWhenItFails()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(Epub, "book");
        var failing = Script("echo 'the page did not load' >&2; exit 3");
        var silent = Script("exit 0");
        var slow = Script("sleep 30");

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Command = ["sh", failing] }));
        var nothing = await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Command = ["sh", silent] }));
        var late = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Command = ["sh", slow], Timeout = TimeSpan.FromMilliseconds(300) }));

        Assert.StartsWith("The Vivliostyle CLI ended with code 3 and made no PDF.", failed.Message, StringComparison.Ordinal);
        Assert.EndsWith("the page did not load", failed.Message, StringComparison.Ordinal);
        Assert.Contains("was not written", nothing.Message, StringComparison.Ordinal);
        Assert.Contains("took longer than", late.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaysHowToGetTheProgramWhenItIsNotThere()
    {
        File.WriteAllText(Epub, "book");

        var missing = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Command = ["swibo-no-such-program"] }));
        var noBook = await Assert.ThrowsAsync<FileNotFoundException>(() => BookPdf.WriteAsync(Path.Combine(_directory, "none.epub"), Pdf));

        var same = await Assert.ThrowsAsync<ArgumentException>(() => BookPdf.WriteAsync(Epub, Path.Combine(_directory, ".", "book.epub")));
        Assert.StartsWith("The PDF would be written over the book it is made of", same.Message, StringComparison.Ordinal);
        Assert.Equal("book", File.ReadAllText(Epub));
        Assert.StartsWith("Could not start 'swibo-no-such-program' to make the PDF:", missing.Message, StringComparison.Ordinal);
        Assert.Contains("needs Node.js", missing.Message, StringComparison.Ordinal);
        Assert.Contains("Write it before making a PDF of it.", noBook.Message, StringComparison.Ordinal);
    }

    private string Script(string body)
    {
        var file = Path.Combine(_directory, Path.GetRandomFileName() + ".sh");
        File.WriteAllText(file, body.ReplaceLineEndings("\n") + "\n");
        return file;
    }
}
