using System.IO.Compression;
using System.Text;
using SwiboStyle.Ssg.EpubCheck;

namespace SwiboStyle.Ssg.Tests;

public sealed class EpubCheckRunnerTests : IDisposable
{
    private const string Container = """
        <?xml version="1.0" encoding="UTF-8"?>
        <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
          <rootfiles><rootfile full-path="item/package.opf" media-type="application/oebps-package+xml" /></rootfiles>
        </container>
        """;

    private const string Package = """
        <?xml version="1.0" encoding="UTF-8"?>
        <package version="3.0" unique-identifier="book-id" xmlns="http://www.idpf.org/2007/opf">
          <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
            <dc:identifier id="book-id">urn:uuid:00000000-0000-4000-8000-000000000001</dc:identifier>
            <dc:title>A sample book</dc:title>
            <dc:language>en</dc:language>
            <meta property="dcterms:modified">2026-01-02T03:04:05Z</meta>
          </metadata>
          <manifest>
            <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav" />
            <item id="first" href="text/first.xhtml" media-type="application/xhtml+xml" />
          </manifest>
          <spine>
            <itemref idref="first" />
          </spine>
        </package>
        """;

    private const string Navigation = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE html>
        <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops">
        <head><title>Contents</title></head>
        <body><nav epub:type="toc"><ol><li><a href="text/first.xhtml#start">First</a></li></ol></nav></body>
        </html>
        """;

    private const string First = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE html>
        <html xmlns="http://www.w3.org/1999/xhtml">
        <head><title>First</title></head>
        <body><h1 id="start">First</h1><p>Text.</p></body>
        </html>
        """;

    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-epubcheck-runner-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string EpubFile => Path.Combine(_directory, "book.epub");

    [Fact]
    public void FindsNothingInABookThatIsInOrder()
    {
        Write(First);

        Assert.Empty(EpubCheckRunner.Check(EpubFile));
    }

    [Fact]
    public void ReportsWhatEpubCheckFindsWithItsIdentifierAndThePlace()
    {
        Write(First.Replace("<p>Text.</p>", "<p>Text. <a href=\"missing.xhtml\">Gone</a></p>", StringComparison.Ordinal));

        var found = Assert.Single(EpubCheckRunner.Check(EpubFile));

        Assert.Equal("RSC-007", found.Id);
        Assert.Equal(DiagnosticSeverity.Error, found.Severity);
        Assert.Equal(EpubFile + "/item/text/first.xhtml", found.File);
        Assert.Equal(5, found.Line);
        Assert.Contains("missing.xhtml", found.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamesTheBookItselfWhenTheFindingIsAboutThePackage()
    {
        Write(First, mimetypeFirst: false);

        var found = EpubCheckRunner.Check(EpubFile);

        Assert.Contains(found, finding => finding.Id == "PKG-006" && finding.File == EpubFile && finding.Line is null);
    }

    [Fact]
    public void LeavesOutInformationUnlessAsked()
    {
        Write(First.Replace("<p>Text.</p>", "<p><ruby>a<rp>(</rp><rt>b</rt><rp>)</rp></ruby></p>", StringComparison.Ordinal));

        Assert.Empty(EpubCheckRunner.Check(EpubFile));
        var all = EpubCheckRunner.Check(EpubFile, new() { IncludeInfo = true });
        Assert.NotEmpty(all);
        Assert.All(all, finding => Assert.Equal(DiagnosticSeverity.Info, finding.Severity));
    }

    [Fact]
    public void WritesMessagesInTheLanguageAsked()
    {
        Write(First.Replace("<p>Text.</p>", "<p><a href=\"missing.xhtml\">Gone</a></p>", StringComparison.Ordinal));

        var english = Assert.Single(EpubCheckRunner.Check(EpubFile)).Message;
        var japanese = Assert.Single(EpubCheckRunner.Check(EpubFile, new() { Locale = "ja" })).Message;

        Assert.NotEqual(english, japanese);
        Assert.Equal(english, Assert.Single(EpubCheckRunner.Check(EpubFile)).Message);
    }

    [Fact]
    public void RefusesAProfileEpubCheckDoesNotHaveAndAFileThatIsNotThere()
    {
        Write(First);

        Assert.Throws<ArgumentException>(() => EpubCheckRunner.Check(EpubFile, new() { Profile = "nosuch" }));
        Assert.Empty(EpubCheckRunner.Check(EpubFile, new() { Profile = "default" }));
        Assert.Throws<FileNotFoundException>(() => EpubCheckRunner.Check(Path.Combine(_directory, "none.epub")));
    }

    [Fact]
    public void SaysWhichEpubCheckRuns()
        => Assert.Equal("5.4.0", EpubCheckRunner.Version);

    private void Write(string first, bool mimetypeFirst = true)
    {
        using var zip = ZipFile.Open(EpubFile, ZipArchiveMode.Create);
        if (!mimetypeFirst)
        {
            Add(zip, "META-INF/container.xml", Container, CompressionLevel.Optimal);
        }

        Add(zip, "mimetype", "application/epub+zip", CompressionLevel.NoCompression);
        if (mimetypeFirst)
        {
            Add(zip, "META-INF/container.xml", Container, CompressionLevel.Optimal);
        }

        Add(zip, "item/package.opf", Package, CompressionLevel.Optimal);
        Add(zip, "item/nav.xhtml", Navigation, CompressionLevel.Optimal);
        Add(zip, "item/text/first.xhtml", first, CompressionLevel.Optimal);
    }

    private static void Add(ZipArchive zip, string name, string text, CompressionLevel level)
    {
        using var stream = zip.CreateEntry(name, level).Open();
        stream.Write(new UTF8Encoding(false).GetBytes(text));
    }
}
