using System.IO.Compression;
using System.Text;
using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.Tests;

public sealed class EpubCheckerTests : IDisposable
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
            <item id="style" href="style/book.css" media-type="text/css" />
          </manifest>
          <spine>
            <itemref idref="first" />
          </spine>
        </package>
        """;

    private const string Navigation = """
        <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops">
        <head><title>Contents</title></head>
        <body><nav epub:type="toc"><ol><li><a href="text/first.xhtml#start">First</a></li></ol></nav></body>
        </html>
        """;

    private const string First = """
        <!DOCTYPE html>
        <html xmlns="http://www.w3.org/1999/xhtml">
        <head><title>First</title><link rel="stylesheet" href="../style/book.css" /></head>
        <body><h1 id="start">First</h1><p><a href="#start">Top</a> <a href="/item/nav.xhtml">Contents</a> <a href="https://example.com/">Out</a></p></body>
        </html>
        """;

    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-epubcheck-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string EpubFile => Path.Combine(_directory, "book.epub");

    [Fact]
    public void FindsNothingInABookThatIsInOrder()
    {
        Write(Files());

        Assert.Empty(EpubChecker.Check(EpubFile).Select(found => found.ToString()));
    }

    [Fact]
    public async Task FindsNothingInWhatTheWriterWrites()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.Map("/text/first/", _ => "<!DOCTYPE html><html><head><title>First</title><link rel=\"stylesheet\" href=\"/style/book.css\"></head><body><h1 id=\"top\">First</h1><svg xmlns=\"http://www.w3.org/2000/svg\"></svg><a href=\"/text/second/#end\">Next</a></body></html>");
        site.Map("/text/second/", _ => "<!DOCTYPE html><html><head><title>Second</title></head><body><p id=\"end\">Second</p></body></html>");
        site.Map("/style/book.css", _ => "body { margin: 0 }");
        await site.WriteEpubAsync(EpubFile, new EpubBook
        {
            Title = "A sample book",
            Identifier = "urn:uuid:00000000-0000-4000-8000-000000000001",
            Language = "en",
            Authors = [new("First Author") { Role = "aut" }],
            Spine = [new("/text/first/", "First"), new("/text/second/", "Second")],
        });

        Assert.Empty(EpubChecker.Check(EpubFile).Select(found => found.ToString()));
    }

    [Fact]
    public void SaysWhatIsWrongWithTheArchive()
    {
        var files = Files();
        Write(files, mimetypeFirst: false);
        Assert.Equal([$"{EpubFile}: error SSG201: The first entry of the archive has to be the file 'mimetype'."], Found());

        Write(files, compressMimetype: true);
        Assert.Equal([$"{EpubFile}: error SSG201: The entry 'mimetype' has to be stored without compression."], Found());

        files["mimetype"] = "application/epub+zip\n";
        Write(files);
        Assert.Equal([$"{EpubFile}: error SSG201: The content of 'mimetype' has to be exactly 'application/epub+zip', with nothing before or after it."], Found());

        Write(Files());
        var whole = File.ReadAllBytes(EpubFile);
        File.WriteAllBytes(EpubFile, whole[..(whole.Length / 2)]);
        Assert.StartsWith($"{EpubFile}: error SSG201: The archive cannot be read: ", Assert.Single(Found()), StringComparison.Ordinal);

        File.WriteAllText(EpubFile, "not an archive at all, only some text that is long enough to read");
        Assert.Equal([$"{EpubFile}: error SSG201: The file is not a ZIP archive."], Found());
    }

    [Fact]
    public void SaysWhatIsWrongWithTheContainer()
    {
        var files = Files();
        files.Remove("META-INF/container.xml");
        Write(files);
        Assert.Equal([$"{EpubFile}: error SSG202: The book has no 'META-INF/container.xml'."], Found());

        files["META-INF/container.xml"] = Container.Replace("item/package.opf", "item/other.opf", StringComparison.Ordinal);
        Write(files);
        Assert.Equal(
            [$"{EpubFile}/META-INF/container.xml(3,15): error SSG202: The container names the package document 'item/other.opf', and the book has no such file."],
            Found());
    }

    [Fact]
    public void SaysWhatThePackageDocumentLacks()
    {
        var files = Files();
        files["item/package.opf"] = Package
            .Replace("<dc:title>A sample book</dc:title>", "<dc:title> </dc:title>", StringComparison.Ordinal)
            .Replace("unique-identifier=\"book-id\"", "unique-identifier=\"other\"", StringComparison.Ordinal)
            .Replace("2026-01-02T03:04:05Z", "2026-01-02", StringComparison.Ordinal)
            .Replace("<itemref idref=\"first\" />", "<itemref idref=\"second\" />", StringComparison.Ordinal);
        Write(files);

        Assert.Equal(
            [
                $"{EpubFile}/item/package.opf(3,4): error SSG203: The metadata needs a dc:title with a value.",
                $"{EpubFile}/item/package.opf(2,2): error SSG203: The attribute 'unique-identifier' of the package has to name the id of a dc:identifier.",
                $"{EpubFile}/item/package.opf(7,6): error SSG203: The metadata needs exactly one dcterms:modified, in UTC and to the second, in the form YYYY-MM-DDThh:mm:ssZ.",
                $"{EpubFile}/item/package.opf(15,6): error SSG204: The spine names 'second', and no manifest item has that id.",
            ],
            Found());
    }

    [Fact]
    public void SaysWhichFilesAndManifestItemsDoNotMatch()
    {
        var files = Files();
        files.Remove("item/style/book.css");
        files["item/image/stray.png"] = "";
        files["item/package.opf"] = Package.Replace(
            "<item id=\"style\"",
            "<item id=\"again\" href=\"text/../text/first.xhtml\" media-type=\"application/xhtml+xml\" />\n    <item id=\"style\"",
            StringComparison.Ordinal);
        Write(files);

        Assert.Equal(
            [
                $"{EpubFile}/item/package.opf(12,6): error SSG205: The manifest lists 'text/../text/first.xhtml' more than once.",
                $"{EpubFile}/item/package.opf(13,6): error SSG205: The manifest lists 'style/book.css', and the book has no such file.",
                $"{EpubFile}/item/image/stray.png: warning SSG206: The file is in the book, and the manifest does not list it.",
                $"{EpubFile}/item/text/first.xhtml(3,50): error SSG207: '../style/book.css' leads to a file that is not in the book.",
            ],
            Found());
    }

    [Fact]
    public void SaysWhichReferencesLeadNowhere()
    {
        var files = Files();
        files["item/nav.xhtml"] = Navigation.Replace("#start", "#gone", StringComparison.Ordinal);
        files["item/text/first.xhtml"] = First
            .Replace("href=\"#start\"", "href=\"#nowhere\"", StringComparison.Ordinal)
            .Replace("<p>", "<p><img src=\"../image/none.png\" alt=\"\" /><a href=\"../../../outside.xhtml\">Away</a>", StringComparison.Ordinal);
        Write(files);

        Assert.Equal(
            [
                "SSG207 item/nav.xhtml: 'text/first.xhtml#gone' leads to the identifier 'gone', and 'item/text/first.xhtml' has no element with it.",
                "SSG207 item/text/first.xhtml: '../image/none.png' leads to a file that is not in the book.",
                "SSG207 item/text/first.xhtml: '../../../outside.xhtml' leads to a file that is not in the book.",
                "SSG207 item/text/first.xhtml: '#nowhere' leads to the identifier 'nowhere', and 'item/text/first.xhtml' has no element with it.",
            ],
            EpubChecker.Check(EpubFile).Select(found => $"{found.Id} {found.File![(EpubFile.Length + 1)..]}: {found.Message}"));
    }

    [Fact]
    public void SaysWhichPropertiesDoNotMatchThePages()
    {
        var files = Files();
        files["item/text/first.xhtml"] = First.Replace(
            "<p>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" /><math xmlns=\"http://www.w3.org/1998/Math/MathML\" /><form action=\"#\"></form><p>",
            StringComparison.Ordinal);
        files["item/nav.xhtml"] = Navigation.Replace("epub:type=\"toc\"", "epub:type=\"landmarks\"", StringComparison.Ordinal);
        files["item/package.opf"] = Package.Replace("properties=\"nav\"", "properties=\"nav svg mathml\"", StringComparison.Ordinal);
        Write(files);

        Assert.Equal(
            [
                "item/nav.xhtml: The manifest item carries the property 'mathml', and the page does not contain MathML.",
                "item/nav.xhtml: The manifest item carries the property 'nav', and the page does not contain a table of contents (nav with epub:type=\"toc\").",
                "item/text/first.xhtml: The page contains SVG, so its manifest item has to carry the property 'svg'.",
                "item/text/first.xhtml: The page contains MathML, so its manifest item has to carry the property 'mathml'.",
                "item/text/first.xhtml: The page contains a script or a form, so its manifest item has to carry the property 'scripted'.",
            ],
            EpubChecker.Check(EpubFile).Where(found => found.Id == EpubChecker.Properties).Select(found => $"{found.File![(EpubFile.Length + 1)..]}: {found.Message}"));

        files["item/package.opf"] = Package
            .Replace(" properties=\"nav\"", "", StringComparison.Ordinal)
            .Replace("media-type=\"text/css\"", "media-type=\"text/css\" properties=\"nav\"", StringComparison.Ordinal);
        Write(files);
        Assert.Contains(Found(), line => line.Contains("The item that carries the property 'nav' has to be an XHTML page; this one is 'text/css'.", StringComparison.Ordinal));

        files["item/package.opf"] = Package.Replace(" properties=\"nav\"", "", StringComparison.Ordinal);
        Write(files);
        Assert.Contains(Found(), line => line.Contains("Exactly one manifest item has to carry the property 'nav'; 0 do.", StringComparison.Ordinal));
    }

    [Fact]
    public void SaysWhichPageIsNotWellFormed()
    {
        var files = Files();
        files["item/text/first.xhtml"] = First.Replace("<p>", "<p>&nbsp;<br>", StringComparison.Ordinal);
        Write(files);

        var only = Assert.Single(EpubChecker.Check(EpubFile));
        Assert.Equal((EpubChecker.Xml, DiagnosticSeverity.Error, $"{EpubFile}/item/text/first.xhtml"), (only.Id, only.Severity, only.File));
    }

    private static Dictionary<string, string> Files() => new(StringComparer.Ordinal)
    {
        ["mimetype"] = "application/epub+zip",
        ["META-INF/container.xml"] = Container,
        ["item/package.opf"] = Package,
        ["item/nav.xhtml"] = Navigation,
        ["item/text/first.xhtml"] = First,
        ["item/style/book.css"] = "body { margin: 0 }",
    };

    private string[] Found() => [.. EpubChecker.Check(EpubFile).Select(found => found.ToString())];

    private void Write(Dictionary<string, string> files, bool mimetypeFirst = true, bool compressMimetype = false)
    {
        File.Delete(EpubFile);
        using var archive = ZipFile.Open(EpubFile, ZipArchiveMode.Create);
        foreach (var (name, text) in files.OrderBy(file => file.Key == "mimetype" == mimetypeFirst ? 0 : 1))
        {
            var stored = name == "mimetype" && !compressMimetype;
            var entry = archive.CreateEntry(name, stored ? CompressionLevel.NoCompression : CompressionLevel.SmallestSize);
            using var stream = entry.Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }
    }
}
