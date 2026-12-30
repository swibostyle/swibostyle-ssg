using System.IO.Compression;
using System.Text;
using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.Tests;

public sealed class EpubWriterTests : IDisposable
{
    private static readonly EpubBook Book = new()
    {
        Title = "A sample book",
        Identifier = "urn:uuid:00000000-0000-4000-8000-000000000001",
        Language = "en",
        Authors = ["First Author", "Second Author"],
        Modified = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
    };

    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-epub-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task WritesThePagesAndFilesOfASiteAsABook()
    {
        await using var site = SampleSite();
        var book = Book with
        {
            Publisher = "A publisher",
            PageProgression = EpubPageProgression.RightToLeft,
            PrimaryWritingMode = "vertical-rl",
            CoverImage = "/image/cover.png",
            Spine =
            [
                new("/text/second/", "Second") { Landmark = "bodymatter", Properties = "page-spread-left" },
                new("/text/first/", "First & foremost") { InNavigation = false, Linear = false },
            ],
        };

        var files = await site.WriteEpubAsync(EpubFile, book);

        Assert.Equal(
            [
                "mimetype", "META-INF/container.xml", "item/package.opf", "item/text/first.xhtml", "item/text/second.xhtml",
                "item/index.xhtml", "item/style/book.css", "item/image/cover.png", "item/nav.xhtml",
            ],
            files);

        using var archive = ZipFile.OpenRead(EpubFile);
        var mimetype = archive.Entries[0];
        Assert.Equal("mimetype", mimetype.FullName);
        Assert.Equal(mimetype.Length, mimetype.CompressedLength);
        Assert.Equal("application/epub+zip", Read(archive, "mimetype"));
        Assert.Contains("full-path=\"item/package.opf\"", Read(archive, "META-INF/container.xml"), StringComparison.Ordinal);

        var package = Read(archive, "item/package.opf");
        Assert.Contains("<dc:title>A sample book</dc:title>", package, StringComparison.Ordinal);
        Assert.Contains("<dc:creator>First Author</dc:creator>", package, StringComparison.Ordinal);
        Assert.Contains("<dc:creator>Second Author</dc:creator>", package, StringComparison.Ordinal);
        Assert.Contains("<dc:publisher>A publisher</dc:publisher>", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"dcterms:modified\">2026-01-02T03:04:05Z</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"primary-writing-mode\" content=\"vertical-rl\" />", package, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"cover\" content=\"item-0005\" />", package, StringComparison.Ordinal);
        Assert.Contains("href=\"image/cover.png\" media-type=\"image/png\" properties=\"cover-image\"", package, StringComparison.Ordinal);
        Assert.Contains("href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"", package, StringComparison.Ordinal);
        Assert.Contains("href=\"index.xhtml\" media-type=\"application/xhtml+xml\" properties=\"svg\"", package, StringComparison.Ordinal);
        Assert.Contains(
            "<spine page-progression-direction=\"rtl\">"
            + "<itemref idref=\"item-0002\" properties=\"page-spread-left\" />"
            + "<itemref idref=\"item-0001\" linear=\"no\" />"
            + "<itemref idref=\"item-0003\" /></spine>",
            package.Replace("\n", "", StringComparison.Ordinal).Replace("  ", "", StringComparison.Ordinal),
            StringComparison.Ordinal);

        var navigation = Read(archive, "item/nav.xhtml");
        Assert.Contains("<nav epub:type=\"toc\" role=\"doc-toc\" id=\"toc\"><h1>Contents</h1><ol><li><a href=\"text/second.xhtml\">Second</a></li></ol></nav>", navigation, StringComparison.Ordinal);
        Assert.Contains("<a epub:type=\"bodymatter\" href=\"text/second.xhtml\">Second</a>", navigation, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaysWhatEachCreatorDidAndHowNamesAreSorted()
    {
        await using var site = SampleSite();
        var book = Book with
        {
            TitleFileAs = "Sample book, A",
            Authors =
            [
                new("First Author") { Role = "aut", FileAs = "Author, First" },
                "Second Author",
                new("An Illustrator") { Role = "ill" },
            ],
            Contributors = [new("A Designer") { Role = "bkd", FileAs = "Designer, A" }],
            Publisher = "A publisher",
            PublisherFileAs = "Publisher, A",
            Series = new("A sample series") { Position = 2.5m, FileAs = "Sample series, A" },
        };

        await site.WriteEpubAsync(EpubFile, book);

        using var archive = ZipFile.OpenRead(EpubFile);
        var package = Read(archive, "item/package.opf");
        Assert.Contains("<dc:title id=\"title\">A sample book</dc:title>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#title\" property=\"file-as\">Sample book, A</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<dc:creator id=\"creator-1\">First Author</dc:creator>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#creator-1\" property=\"role\" scheme=\"marc:relators\">aut</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#creator-1\" property=\"file-as\">Author, First</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<dc:creator>Second Author</dc:creator>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#creator-3\" property=\"role\" scheme=\"marc:relators\">ill</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<dc:contributor id=\"contributor-1\">A Designer</dc:contributor>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#contributor-1\" property=\"role\" scheme=\"marc:relators\">bkd</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<dc:publisher id=\"publisher\">A publisher</dc:publisher>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#publisher\" property=\"file-as\">Publisher, A</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"belongs-to-collection\" id=\"series\">A sample series</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#series\" property=\"collection-type\">series</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#series\" property=\"group-position\">2.5</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta refines=\"#series\" property=\"file-as\">Sample series, A</meta>", package, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("author")]
    [InlineData("AUT")]
    [InlineData("")]
    public async Task RefusesARoleThatIsNotARelatorCode(string role)
    {
        await using var site = SampleSite();

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Authors = [new("First Author") { Role = role }] }));

        Assert.Contains("MARC relator code", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MakesAPageAContentDocument()
    {
        await using var site = SampleSite();

        await site.WriteEpubAsync(EpubFile, Book);

        using var archive = ZipFile.OpenRead(EpubFile);
        Assert.Equal(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE html>\n"
            + "<html lang=\"en\" xmlns:epub=\"http://www.idpf.org/2007/ops\" xmlns=\"http://www.w3.org/1999/xhtml\">"
            + "<head><meta charset=\"UTF-8\" /><link rel=\"stylesheet\" href=\"../style/book.css\" /><title>First</title></head>"
            + "<body><p hidden=\"\">Tea&#160;time<br />"
            + "<a href=\"second.xhtml#part\">next</a> <a href=\"../index.xhtml\">top</a> <a href=\"https://example.com/a/\">out</a> <a href=\"#here\">here</a>"
            + "</p><div></div><section epub:type=\"chapter\"></section></body></html>\n",
            Read(archive, "item/text/first.xhtml").Replace("\u00A0", "&#160;", StringComparison.Ordinal));
        Assert.Contains("<img src=\"image/cover.png\" alt=\"\" />", Read(archive, "item/index.xhtml"), StringComparison.Ordinal);
        Assert.Contains("<svg xmlns=\"http://www.w3.org/2000/svg\"><circle r=\"1\" /></svg>", Read(archive, "item/index.xhtml"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FollowsReferencesAsABrowserWould()
    {
        await using var site = SampleSite();
        site.Map("/image/my cover 表.png", _ => new byte[] { 0x89, 0x50, 0x4E, 0x47 });
        site.Map(
            "/text/third/",
            _ => "<html><body><p class = \"note\" hidden><a href=\".\">here</a> <a href=\"../..\">up</a> <a href=\"../second/.\">second</a>"
                + "<img src=\"/image/my%20cover%20%E8%A1%A8.png\" alt = ''></p></body></html>");

        await site.WriteEpubAsync(EpubFile, Book);

        using var archive = ZipFile.OpenRead(EpubFile);
        Assert.Contains(
            "<body><p class=\"note\" hidden=\"\"><a href=\"third.xhtml\">here</a> <a href=\"../index.xhtml\">up</a> <a href=\"second.xhtml\">second</a>"
            + "<img src=\"../image/my%20cover%20%E8%A1%A8.png\" alt=\"\" /></p></body>",
            Read(archive, "item/text/third.xhtml"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task WritesTheSameBytesForTheSameBook()
    {
        await using var first = SampleSite();
        await using var second = SampleSite();
        var other = Path.Combine(_directory, "other.epub");

        await first.WriteEpubAsync(EpubFile, Book);
        await second.WriteEpubAsync(other, Book);

        Assert.Equal(File.ReadAllBytes(EpubFile), File.ReadAllBytes(other));
    }

    [Theory]
    [InlineData("<html><body><p>open</body></html>", "text/broken/index.html: the page is not well-formed XML")]
    [InlineData("<html><body><a href=\"/missing/\">x</a></body></html>", "text/broken/index.html: the reference '/missing/' leads to nothing in the book.")]
    [InlineData("<html><body><a href=\"../../../up/\">x</a></body></html>", "text/broken/index.html: the reference '../../../up/' leads to nothing in the book.")]
    [InlineData("<p>no document</p>", "text/broken/index.html: a page of a book has to be a whole document")]
    public async Task StopsOnAPageABookCannotHold(string html, string expectedMessage)
    {
        await using var site = SampleSite();
        site.Map("/text/broken/", _ => html);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => site.WriteEpubAsync(EpubFile, Book));

        Assert.StartsWith(expectedMessage, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopsOnWhatTheBookDescriptionGetsWrong()
    {
        await using var unknownType = SampleSite();
        unknownType.Map("/data.bin", _ => new byte[] { 1 });
        await using var site = SampleSite();
        await using var empty = StaticSite.CreateBuilder().Build();
        empty.Map("/style/book.css", _ => "p { margin: 0; }");

        var type = await Assert.ThrowsAsync<InvalidOperationException>(() => unknownType.WriteEpubAsync(EpubFile, Book));
        var spine = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Spine = [new("/text/none/", "None")] }));
        var cover = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { CoverImage = "/text/first/" }));
        var pages = await Assert.ThrowsAsync<InvalidOperationException>(() => empty.WriteEpubAsync(EpubFile, Book));

        Assert.StartsWith("data.bin: a book does not hold files of this type.", type.Message, StringComparison.Ordinal);
        Assert.Equal("The reading order names '/text/none/', which is not a page of the site, or is named twice.", spine.Message);
        Assert.Equal("The cover image '/text/first/' is not an image of the site.", cover.Message);
        Assert.Equal("The book has no page.", pages.Message);
    }

    [Fact]
    public async Task ShowsTheRunsOfTextThatTheBookNamesAsImages()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.Map("/text/one/", _ => "<html><head><title>Stars *</title><style>p::before { content: \"*\"; }</style></head>"
            + "<body><p>a*b<em>*</em></p><svg><text>*</text></svg></body></html>");
        site.Map("/two/", _ => "<html><head><title>Two</title></head><body><p>+ and *</p></body></html>");

        var files = await site.WriteEpubAsync(EpubFile, Book with { TextImages = new MarkImages(), TextImageDirectory = "/glyphs/" });

        Assert.Equal(
            ["mimetype", "META-INF/container.xml", "item/package.opf", "item/text/one.xhtml", "item/two.xhtml", "item/glyphs/002a.png", "item/glyphs/002b.png", "item/nav.xhtml"],
            files);
        using var archive = ZipFile.OpenRead(EpubFile);
        var one = Read(archive, "item/text/one.xhtml");
        Assert.Contains("<title>Stars *</title>", one, StringComparison.Ordinal);
        Assert.Contains("content: \"*\"", one, StringComparison.Ordinal);
        Assert.Contains(
            "<p>a<img class=\"mark\" src=\"../glyphs/002a.png\" alt=\"*\" />b<em><img class=\"mark\" src=\"../glyphs/002a.png\" alt=\"*\" /></em></p>",
            one,
            StringComparison.Ordinal);
        Assert.Contains("<text>*</text>", one, StringComparison.Ordinal);
        Assert.Contains("<p><img class=\"mark\" src=\"glyphs/002b.png\" alt=\"plus\" /> and <img class=\"mark\" src=\"glyphs/002a.png\" alt=\"*\" /></p>", Read(archive, "item/two.xhtml"), StringComparison.Ordinal);
        Assert.Contains("href=\"glyphs/002a.png\" media-type=\"image/png\"", Read(archive, "item/package.opf"), StringComparison.Ordinal);
        using var image = archive.GetEntry("item/glyphs/002a.png")!.Open();
        Assert.Equal('*', image.ReadByte());
    }

    [Fact]
    public async Task WritesTheLayoutAndMoreMetadataWhenTheBookGivesThem()
    {
        await using var site = SampleSite();
        var book = Book with
        {
            Rendition = new() { Layout = "reflowable", Spread = "auto" },
            Prefixes = new Dictionary<string, string> { ["ebpaj"] = "http://www.ebpaj.jp/" },
            Meta = [EpubMeta.Property("ebpaj:guide-version", "1.1.3"), EpubMeta.Named("original-resolution", "1600x2400"), EpubMeta.Property("schema:accessMode", "textual")],
        };

        await site.WriteEpubAsync(EpubFile, book);

        using var archive = ZipFile.OpenRead(EpubFile);
        var package = Read(archive, "item/package.opf");
        Assert.Contains(" prefix=\"ebpaj: http://www.ebpaj.jp/\"", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"rendition:layout\">reflowable</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"rendition:spread\">auto</meta>", package, StringComparison.Ordinal);
        Assert.DoesNotContain("rendition:orientation", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"ebpaj:guide-version\">1.1.3</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"schema:accessMode\">textual</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"original-resolution\" content=\"1600x2400\" />", package, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaysHowTheBookCanBeRead()
    {
        await using var site = SampleSite();
        var book = Book with
        {
            Accessibility = new()
            {
                AccessModesSufficient = [["textual"], ["textual", "visual"]],
                Features = ["alternativeText", "readingOrder"],
                Hazards = ["none"],
                Summary = "Every image has a description.",
                ConformsTo = "EPUB Accessibility 1.1 - WCAG 2.2 Level AA",
                CertifiedBy = "Example Press",
            },
        };

        await site.WriteEpubAsync(EpubFile, book);

        using var archive = ZipFile.OpenRead(EpubFile);
        var package = Read(archive, "item/package.opf");
        Assert.Contains(
            "<meta property=\"schema:accessMode\">textual</meta><meta property=\"schema:accessMode\">visual</meta>"
                + "<meta property=\"schema:accessModeSufficient\">textual</meta><meta property=\"schema:accessModeSufficient\">textual,visual</meta>"
                + "<meta property=\"schema:accessibilityFeature\">alternativeText</meta><meta property=\"schema:accessibilityFeature\">readingOrder</meta>"
                + "<meta property=\"schema:accessibilityFeature\">tableOfContents</meta>"
                + "<meta property=\"schema:accessibilityHazard\">none</meta>"
                + "<meta property=\"schema:accessibilitySummary\">Every image has a description.</meta>"
                + "<meta property=\"dcterms:conformsTo\" id=\"conformance\">EPUB Accessibility 1.1 - WCAG 2.2 Level AA</meta>"
                + "<meta property=\"a11y:certifiedBy\" refines=\"#conformance\">Example Press</meta>",
            package.ReplaceLineEndings("").Replace("    ", "", StringComparison.Ordinal),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaysTheLeastWhenTheBookOnlyAsksForAccessibilityMetadata()
    {
        await using var site = SampleSite();

        await site.WriteEpubAsync(EpubFile, Book with { Accessibility = new() });

        using var archive = ZipFile.OpenRead(EpubFile);
        var package = Read(archive, "item/package.opf");
        Assert.Contains("<meta property=\"schema:accessMode\">visual</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"schema:accessibilityFeature\">tableOfContents</meta>", package, StringComparison.Ordinal);
        Assert.Contains("<meta property=\"schema:accessibilityHazard\">unknown</meta>", package, StringComparison.Ordinal);
        Assert.DoesNotContain("accessModeSufficient", package, StringComparison.Ordinal);
        Assert.DoesNotContain("conformsTo", package, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusesAccessibilityMetadataThatContradictsItself()
    {
        await using var site = SampleSite();

        var hazards = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Accessibility = new() { Hazards = ["none", "flashing"] } }));
        var features = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Accessibility = new() { Features = ["none"] } }));
        var claim = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Accessibility = new() { ConformsTo = "EPUB Accessibility 1.1 - WCAG 2.2 Level A" } }));
        var word = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Accessibility = new() { AccessModes = ["by eye"] } }));

        Assert.Contains("Either stands alone", hazards.Message, StringComparison.Ordinal);
        Assert.Contains("leave those two out", features.Message, StringComparison.Ordinal);
        Assert.Contains("Set CertifiedBy", claim.Message, StringComparison.Ordinal);
        Assert.Contains("'by eye' is not an access mode", word.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusesMetadataThatAReadingSystemCouldNotRead()
    {
        await using var site = SampleSite();

        var layout = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Rendition = new() { Layout = "fixed" } }));
        var prefix = await Assert.ThrowsAsync<InvalidOperationException>(
            () => site.WriteEpubAsync(EpubFile, Book with { Meta = [EpubMeta.Property("ebpaj:guide-version", "1.1.3")] }));

        Assert.Contains("reflowable, pre-paginated", layout.Message, StringComparison.Ordinal);
        Assert.Contains("the prefix 'ebpaj'", prefix.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PassesImagesThroughWhatTheBookSetsForThem()
    {
        await using var site = SampleSite();
        var images = new Recolor();

        await site.WriteEpubAsync(EpubFile, Book with { Images = images });

        using var archive = ZipFile.OpenRead(EpubFile);
        Assert.Equal(["/image/cover.png image/png"], images.Seen);
        using var stream = archive.GetEntry("item/image/cover.png")!.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        Assert.Equal([1, 2, 3], memory.ToArray());
    }

    [Fact]
    public async Task EndsPreformattedTextWithoutALineBreak()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.Map("/", _ => "<html><head><title>Code</title></head><body><pre><code>one\ntwo\n</code></pre><pre>three\n<b>four</b></pre></body></html>");

        await site.WriteEpubAsync(EpubFile, Book with { Spine = [] });

        using var archive = ZipFile.OpenRead(EpubFile);
        var page = Read(archive, "item/index.xhtml");
        Assert.Contains("<pre><code>one\ntwo</code></pre><pre>three\n<b>four</b></pre>", page, StringComparison.Ordinal);
    }

    private sealed class Recolor : IBookImages
    {
        public List<string> Seen { get; } = [];

        public byte[]? Process(BookImageSource image)
        {
            Seen.Add($"{image.Path} {image.MediaType}");
            return [1, 2, 3];
        }
    }

    private string EpubFile => Path.Combine(_directory, "book.epub");

    private static StaticSite SampleSite()
    {
        var site = StaticSite.CreateBuilder().Build();
        site.Map(
            "/text/first/",
            _ => "<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"UTF-8\"><link rel=\"stylesheet\" href=\"/style/book.css\"><title>First</title></head>"
                + "<body><p hidden>Tea&nbsp;time<br>"
                + "<a href=\"../second/#part\">next</a> <a href=\"/\">top</a> <a href=\"https://example.com/a/\">out</a> <a href=\"#here\">here</a>"
                + "</p><div markdown=\"1\"></div><section epub:type=\"chapter\"></section></body></html>");
        site.Map("/text/second/", _ => "<html><head><title>Second</title></head><body><p id=\"part\">Second</p></body></html>");
        site.Map("/", _ => "<html><head><title>Top</title></head><body><img src=\"image/cover.png\" alt=\"\"><svg><circle r=\"1\"/></svg></body></html>");
        site.Map("/style/book.css", _ => "p { margin: 0; }");
        site.Map("/image/cover.png", _ => new byte[] { 0x89, 0x50, 0x4E, 0x47 });
        return site;
    }

    private static string Read(ZipArchive archive, string name)
    {
        using var reader = new StreamReader(archive.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Shows every asterisk and plus sign as an image whose content is that character. The plus sign is read aloud as a word.</summary>
    private sealed class MarkImages : ITextImages
    {
        public IReadOnlyList<TextImageRun> Find(string text)
            => [.. Enumerable.Range(0, text.Length).Where(index => text[index] is '*' or '+').Select(index => new TextImageRun(index, 1))];

        public TextImage Draw(string run) => new(Encoding.ASCII.GetBytes(run), "mark") { Alt = run == "+" ? "plus" : null };
    }
}
