using System.IO.Compression;
using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.Tests;

/// <summary>
/// The real viewer is not on the machines that run these tests, so a page stands in for it: it reads the
/// package document it was pointed at and says it is done, as the viewer does. The tests that print need a
/// browser and pass without one.
/// </summary>
public sealed class BookPdfTests : IDisposable
{
    private const string StandIn = """
        <!DOCTYPE html>
        <html><head><meta charset="utf-8"><title>stand-in</title></head><body><script>
        const options = new URLSearchParams(location.hash.slice(1));
        if (options.get('src').endsWith('never.opf')) {
          console.error('the stand-in will not finish');
        } else {
          fetch(options.get('src')).then(answer => answer.text()).then(text => {
            if (text.includes('<package')) {
              const page = document.createElement('div');
              page.setAttribute('data-vivliostyle-page-container', 'true');
              page.textContent = text.length + ' ' + (options.get('style') || '');
              const heading = document.createElement('h1');
              heading.textContent = 'First chapter';
              page.append(heading);
              if ((options.get('style') || '').includes('marks')) {
                page.style.width = '816px';
                page.style.height = '1056px';
                const bleed = document.createElement('div');
                bleed.setAttribute('data-vivliostyle-bleed-box', 'true');
                bleed.style.inset = '48px';
                bleed.style.padding = '12px';
                page.append(bleed);
              }
              document.body.append(page);
            }
            window.coreViewer = { readyState: 'complete' };
          });
        }
        </script></body></html>
        """;

    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-pdf-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Epub => Path.Combine(_directory, "book.epub");

    private string Pdf => Path.Combine(_directory, "out", "book.pdf");

    private static string? Browser =>
        Environment.GetEnvironmentVariable("SWIBO_TEST_BROWSER") is { Length: > 0 } set
            ? set
            : new[] { "google-chrome", "google-chrome-stable", "chromium", "chromium-browser" }
                .SelectMany(name => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(directory => Path.Combine(directory, name)))
                .FirstOrDefault(File.Exists);

    [Fact]
    public async Task PrintsTheBookTheViewerLaidOut()
    {
        if (Browser is not { } browser)
        {
            return;
        }

        WriteBook("item/package.opf", "<package/>");
        var options = new BookPdfOptions
        {
            Tools = new BookPdfTools { Browser = browser, BrowserArguments = ["--no-sandbox"], ViewerDirectory = Viewer() },
            Size = "128mm,182mm",
            CropMarks = true,
            Bleed = "3mm",
            Colors = new Dictionary<string, BookPdfColor> { ["#000000"] = BookPdfColor.BlackOnly },
        };

        await BookPdf.WriteAsync(Epub, Pdf, options);

        var file = File.ReadAllBytes(Pdf);
        Assert.Equal("%PDF-"u8.ToArray(), file[..5]);
        var text = System.Text.Encoding.Latin1.GetString(file);
        Assert.Contains("/BleedBox [36 36 576 756]", text, StringComparison.Ordinal);
        Assert.Contains("/TrimBox [45 45 567 747]", text, StringComparison.Ordinal);
        Assert.Contains("/Outlines", text, StringComparison.Ordinal);
        Assert.DoesNotContain(BookPdfChecker.Check(Pdf, rgb: true), found => found.Message.Contains("#000000", StringComparison.Ordinal));

        await BookPdf.WriteAsync(Epub, Pdf, options with { CropMarks = false, Outline = false, Colors = new Dictionary<string, BookPdfColor>() });

        text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Pdf));
        Assert.DoesNotContain("/TrimBox", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/Outlines", text, StringComparison.Ordinal);
        Assert.Contains(BookPdfChecker.Check(Pdf, rgb: true), found => found.Message.Contains("#000000", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SaysWhatThePageReportedWhenTheLayoutDoesNotFinish()
    {
        if (Browser is not { } browser)
        {
            return;
        }

        WriteBook("never.opf", "<package/>");
        var options = new BookPdfOptions { Tools = new BookPdfTools { Browser = browser, BrowserArguments = ["--no-sandbox"], ViewerDirectory = Viewer() }, Timeout = TimeSpan.FromSeconds(4) };

        var late = await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdf.WriteAsync(Epub, Pdf, options));

        Assert.StartsWith("Making the PDF took longer than 00:00:04 and was stopped.", late.Message, StringComparison.Ordinal);
        Assert.Contains("the stand-in will not finish", late.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Pdf));
    }

    [Fact]
    public async Task SaysSoWhenTheViewerLaidOutNoPage()
    {
        if (Browser is not { } browser)
        {
            return;
        }

        WriteBook("item/package.opf", "not a package document");
        var options = new BookPdfOptions { Tools = new BookPdfTools { Browser = browser, BrowserArguments = ["--no-sandbox"], ViewerDirectory = Viewer() } };

        var empty = await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdf.WriteAsync(Epub, Pdf, options));

        Assert.StartsWith("The viewer finished and laid out no page.", empty.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Pdf));
    }

    [Fact]
    public async Task SaysSoWhenTheBrowserEndsAtOnce()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        WriteBook("item/package.opf", "<package/>");
        var script = Path.Combine(_directory, "browser.sh");
        File.WriteAllText(script, "#!/bin/sh\necho 'cannot open display' >&2\nexit 3\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var ended = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Tools = new BookPdfTools { Browser = script, ViewerDirectory = Viewer() } }));

        Assert.Contains("ended (code 3) before it could be told what to do.", ended.Message, StringComparison.Ordinal);
        Assert.Contains("cannot open display", ended.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusesWhatCannotWorkBeforeStartingAnything()
    {
        var missing = await Assert.ThrowsAsync<FileNotFoundException>(() => BookPdf.WriteAsync(Epub, Pdf));
        Assert.StartsWith($"The book '{Epub}' does not exist.", missing.Message, StringComparison.Ordinal);

        File.WriteAllText(Epub, "book");
        var same = await Assert.ThrowsAsync<ArgumentException>(() => BookPdf.WriteAsync(Epub, Path.Combine(_directory, ".", "book.epub")));
        Assert.StartsWith("The PDF would be written over the book it is made of", same.Message, StringComparison.Ordinal);
        Assert.Equal("book", File.ReadAllText(Epub));

        var size = await Assert.ThrowsAsync<ArgumentException>(() => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Size = "A5} body{display:none" }));
        Assert.StartsWith("'A5} body{display:none' is not a value for Size", size.Message, StringComparison.Ordinal);

        var browser = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Tools = new BookPdfTools { Browser = "swibo-no-such-browser" } }));
        Assert.Equal("The browser 'swibo-no-such-browser' that should make the PDF was not found.", browser.Message);

        var viewer = await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Tools = new BookPdfTools { Browser = Epub, ViewerDirectory = _directory } }));
        Assert.Equal($"'{_directory}' does not hold the Vivliostyle viewer: it has no index.html.", viewer.Message);
    }

    [Fact]
    public async Task UnpacksNoViewerPackageButTheExpectedOne()
    {
        var target = Path.Combine(_directory, "viewer");
        using var other = new MemoryStream("not the viewer"u8.ToArray());

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => BookPdfViewer.InstallAsync(other, target));

        Assert.StartsWith($"The package is not the Vivliostyle viewer {BookPdfViewer.Version} that was expected", refused.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(target));
        Assert.EndsWith($"/viewer-{BookPdfViewer.Version}.tgz", BookPdfViewer.PackageUri.AbsolutePath, StringComparison.Ordinal);
    }

    private string Viewer()
    {
        var viewer = Path.Combine(_directory, "stand-in");
        Directory.CreateDirectory(viewer);
        File.WriteAllText(Path.Combine(viewer, "index.html"), StandIn);
        return viewer;
    }

    private void WriteBook(string packagePath, string package)
    {
        using var archive = ZipFile.Open(Epub, ZipArchiveMode.Create);
        Write("META-INF/container.xml", $"""<container><rootfiles><rootfile full-path="{packagePath}"/></rootfiles></container>""");
        Write(packagePath, package);

        void Write(string name, string text)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
    }

    [Fact]
    public async Task ReadsNothingFromTheEnvironmentToChooseItsPrograms()
    {
        WriteBook("item/package.opf", "<package/>");
        File.WriteAllText(Path.Combine(_directory, "in.pdf"), "pdf");
        string[] names = ["SWIBO_BROWSER", "SWIBO_GHOSTSCRIPT"];
        foreach (var name in names)
        {
            Environment.SetEnvironmentVariable(name, Path.Combine(_directory, "named-in-the-environment"));
        }

        try
        {
            var browser = await Record.ExceptionAsync(() => BookPdf.WriteAsync(Epub, Pdf, new BookPdfOptions { Tools = new BookPdfTools { ViewerDirectory = Viewer(), BrowserArguments = ["--no-sandbox"] }, Timeout = TimeSpan.FromSeconds(20) }));
            var press = await Record.ExceptionAsync(() => BookPdfPress.WriteAsync(Path.Combine(_directory, "in.pdf"), Path.Combine(_directory, "press.pdf"), new BookPdfPressOptions { Timeout = TimeSpan.FromSeconds(20) }));

            Assert.DoesNotContain("named-in-the-environment", browser?.Message ?? "", StringComparison.Ordinal);
            Assert.DoesNotContain("named-in-the-environment", press?.Message ?? "", StringComparison.Ordinal);
        }
        finally
        {
            foreach (var name in names)
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }
    }
}
