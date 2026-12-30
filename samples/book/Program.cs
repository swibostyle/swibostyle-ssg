using Microsoft.Extensions.Configuration;
using SwiboStyle.Ssg;
using SwiboStyle.Ssg.Epub;
using SwiboStyle.Ssg.Lint;
using SwiboStyle.Ssg.Markdown;
using SwiboStyle.Ssg.Samples.Book;
using SwiboStyle.Ssg.Samples.Book.Components;

var linter = SourceLinter.CreateDefault()
    .Add(new FrontMatterKeys(["htmlClass", .. EpubSpineItem.FrontMatterKeys]))
    .Add(new BookMarkup(), DiagnosticSeverity.Error)
    .Add(new RadicalCharacters(), DiagnosticSeverity.Error)
    .Add(new PastedCharacters(), DiagnosticSeverity.Error)
    .Add(new InvisibleCharacters())
    .Add(new CharacterForms())
    .Add(new UnnormalizedText())
    .AddAccessibility();
if (args is ["lint"])
{
    return linter.CheckMarkdown("Pages", Book.Markdown).Write() ? 1 : 0;
}

// dotnet run -c Print -- pdf also makes a PDF of the book that was written (it needs Chrome, Chromium or Edge).
// dotnet run -c Print -- pdf press also converts that PDF for a press with Ghostscript.
// Where those programs are differs from machine to machine. The library reads no settings of its own: this
// program reads them (appsettings.json, then appsettings.Local.json, which is not committed, then environment
// variables such as Pdf__Browser) into BookPdfTools, the type that gathers them, and hands that over.
var tools = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("appsettings.json", optional: true)
    .AddJsonFile("appsettings.Local.json", optional: true)
    .AddEnvironmentVariables()
    .Build()
    .GetSection("Pdf")
    .Get<BookPdfTools>() ?? new BookPdfTools();

var makePdf = args is ["pdf", ..];
if (makePdf)
{
    args = args[1..];
}

var forPress = makePdf && args is ["press", ..];
if (forPress)
{
    args = args[1..];
}

var epubFile = args is [var file] && !SitePreview.IsRequested(args) ? file : $"dist/book-{Book.Target}.epub";

return await SitePreview.RunAsync(args, async () =>
{
    if (linter.CheckMarkdown("Pages", Book.Markdown).Write())
    {
        throw new InvalidOperationException("The sources have errors; they are listed above.");
    }

    var builder = StaticSite.CreateBuilder();
    builder.Target = Book.Target;
    await using var site = builder.Build();
    var chapters = site.MapMarkdownPages<ChapterPage>("Pages", Book.Markdown, typeof(Book).Assembly);
    site.MapPages("/", "Pages/", typeof(Book).Assembly);
    site.MapFiles("/", "Pages").Exclude("**/*.md", "**/*.razor");
    site.MapFiles("/", "Pages").Include("style/print.css").IncludeIf("print");

    var files = await site.WriteEpubAsync(epubFile, new EpubBook
    {
        Title = Book.Title,
        Identifier = "urn:uuid:5b0f6f0e-6f0b-4c53-9d0b-2f7f3f1f6a11",
        Language = "ja",
        Authors = [new("架空 太郎") { Role = "aut", FileAs = "カクウ タロウ" }],
        Publisher = "見本出版",
        Series = new("見本叢書") { Position = 1 },
        Modified = new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero),
        PageProgression = EpubPageProgression.RightToLeft,
        PrimaryWritingMode = "vertical-rl",
        CoverImage = "/image/cover.svg",
        Accessibility = new()
        {
            AccessModesSufficient = [["textual"]],
            Features = ["alternativeText", "readingOrder", "rubyAnnotations", "verticalWriting", "displayTransformability"],
            Hazards = ["none"],
            Summary = "本文はすべてテキストで、画像には代替テキストがあります。",
        },
        ContentsTitle = "目次",
        Spine =
        [
            new("/xhtml/cover/", "表紙") { Landmark = "cover", InNavigation = false },
            .. EpubSpineItem.FromDocuments(chapters),
            new("/xhtml/colophon/", "奥付"),
        ],
    });

    if (EpubChecker.Check(epubFile).Write())
    {
        throw new InvalidOperationException("The book that was written has errors; they are listed above.");
    }

    Console.WriteLine($"Wrote {files.Count} files to {epubFile}.");
    if (makePdf)
    {
        var pdfFile = Path.ChangeExtension(epubFile, ".pdf") is var changed && changed != epubFile ? changed : epubFile + ".pdf";
        await BookPdf.WriteAsync(epubFile, pdfFile, new BookPdfOptions
        {
            Tools = tools,
            CropMarks = true,
            Bleed = "3mm",
            // What the RGB colours of the page are in print: black text is black ink only, and the marks,
            // which the viewer draws in #010101, print on every plate.
            Colors = new Dictionary<string, BookPdfColor>
            {
                ["#000000"] = BookPdfColor.BlackOnly,
                ["#010101"] = BookPdfColor.Registration,
            },
        });
        BookPdfChecker.Check(pdfFile).Write();
        if (forPress)
        {
            var pressFile = Path.ChangeExtension(pdfFile, ".press.pdf");
            await BookPdfPress.WriteAsync(pdfFile, pressFile, new BookPdfPressOptions { Tools = tools });
            BookPdfChecker.Check(pressFile, rgb: true).Write();
            Console.WriteLine($"Wrote {pressFile}.");
        }
        Console.WriteLine($"Wrote {pdfFile}.");
    }

    return epubFile;
});
