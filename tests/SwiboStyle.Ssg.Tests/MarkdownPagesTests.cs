using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Tests;

public sealed class MarkdownPagesTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-ssg-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void ReadsFrontMatterAndLeavesItOutOfTheBody()
    {
        var document = MarkdownTree.Convert(
            "colophon.md",
            "---\ntitle: Colophon\norder: 900\nclass: vertical last-page\ninNavigation: true\n# a comment\nquoted: \"left: right\"\n---\n\n# About this book\n");

        Assert.Equal("Colophon", document.Title);
        Assert.Equal(["title", "order", "class", "inNavigation", "quoted"], document.Metadata.Keys);
        Assert.Equal(900, document.Metadata.GetInteger("order"));
        Assert.Equal("vertical last-page", document.Metadata.GetString("class"));
        Assert.True(document.Metadata.GetBoolean("inNavigation"));
        Assert.False(document.Metadata.GetBoolean("inGuide"));
        Assert.Equal("left: right", document.Metadata.GetString("quoted"));
        Assert.Null(document.Metadata.GetString("missing"));
        Assert.DoesNotContain("order", document.Html, StringComparison.Ordinal);
        Assert.Contains("About this book</h1>", document.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadsListsWrittenEitherWay()
    {
        var (metadata, body) = MarkdownMetadata.Split(
            "news.md",
            "---\ntags: [first, 'second, with a comma', \"third\"]\nauthors:\n  - Aoi\n  - 'Ren'\nempty: []\n---\nBody\n");

        Assert.Equal(["first", "second, with a comma", "third"], metadata.GetList("tags"));
        Assert.Equal(["Aoi", "Ren"], metadata.GetList("authors"));
        Assert.Empty(metadata.GetList("empty"));
        Assert.True(metadata.Contains("empty"));
        Assert.Equal("Body\n", body);
    }

    [Fact]
    public void KeepsEscapedQuotesInsideAListItem()
    {
        var (metadata, _) = MarkdownMetadata.Split(
            "news.md",
            "---\nsingle: ['it''s, fine', next]\ndouble: [\"say \\\"hi\\\", then\", next]\n---\nBody\n");

        Assert.Equal(["it's, fine", "next"], metadata.GetList("single"));
        Assert.Equal(["say \"hi\", then", "next"], metadata.GetList("double"));
    }

    [Fact]
    public void TakesAFileWithoutFrontMatterAsItIs()
    {
        var document = MarkdownTree.Convert("guide.md", "# Guide\n\n---\n\nAfter a rule.\n");

        Assert.Equal("Guide", document.Title);
        Assert.Empty(document.Metadata.Keys);
        Assert.Contains("<hr />", document.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("---\ntitle: Open\n", "guide.md(2)", "not closed")]
    [InlineData("---\nbook:\n  title: Nested\n---\n", "guide.md(3)", "nested keys")]
    [InlineData("---\njust text\n---\n", "guide.md(2)", "expected 'key: value'")]
    [InlineData("---\ntitle: A\ntitle: B\n---\n", "guide.md(3)", "written twice")]
    [InlineData("---\nsummary: |\n---\n", "guide.md(2)", "starting with '|'")]
    [InlineData("---\n- stray\n---\n", "guide.md(2)", "has to follow a key")]
    public void RefusesFrontMatterItDoesNotUnderstand(string markdown, string expectedPlace, string expectedReason)
    {
        var failure = Assert.Throws<FormatException>(() => MarkdownTree.Convert("guide.md", markdown));

        Assert.Contains(expectedPlace, failure.Message, StringComparison.Ordinal);
        Assert.Contains(expectedReason, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PutsWrittenClassesOnTheElementBefore()
    {
        var document = MarkdownTree.Convert(
            "character.md",
            "# Aoi\n\n## AOI the engineer {.reading}\n\n![](portrait.png){.wide}\n\n<div class=\"profile\">\n\n**Born** in spring.\n\n</div>\n");

        Assert.Contains("<h2 id=\"aoi-the-engineer\" class=\"reading\">AOI the engineer</h2>", document.Html, StringComparison.Ordinal);
        Assert.Contains("class=\"wide\"", document.Html, StringComparison.Ordinal);
        Assert.Contains("<strong>Born</strong>", document.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MapsTheMarkdownFilesOfADirectoryAsPagesDrawnByALayout()
    {
        var pages = Path.Combine(_directory, "Pages");
        Directory.CreateDirectory(Path.Combine(pages, "guide"));
        File.WriteAllText(Path.Combine(pages, "index.md"), "---\ntitle: Home\nclass: cover\n---\n\nSee the [guide](guide/start.md).\n");
        File.WriteAllText(Path.Combine(pages, "guide", "start.md"), "# Getting started\n");
        File.WriteAllText(Path.Combine(pages, "Counter.razor"), "@page \"/counter/\"\n");
        File.WriteAllText(Path.Combine(pages, "Notes.md.razor"), "# Not a plain Markdown file\n");
        await using var site = StaticSite.CreateBuilder().Build();

        var documents = site.MapMarkdownPages<MarkdownLayout>(pages);
        var output = Path.Combine(_directory, "dist");
        var written = await site.GenerateAsync(output);

        Assert.Equal(["/guide/start/", "/"], documents.Select(document => document.Path.Value));
        Assert.Equal(["guide/start/index.html", "index.html"], written.Order(StringComparer.Ordinal));
        Assert.Equal(
            "<!DOCTYPE html>\n<title>Home</title><body class=\"cover\"><p>See the <a href=\"/guide/start/\">guide</a>.</p>\n</body>",
            File.ReadAllText(Path.Combine(output, "index.html")));
    }

    [Fact]
    public async Task ServesAFileAtTheRouteOfItsFrontMatterAndLeadsLinksThere()
    {
        var pages = Path.Combine(_directory, "Pages");
        Directory.CreateDirectory(Path.Combine(pages, "xhtml"));
        File.WriteAllText(Path.Combine(pages, "xhtml", "p-010-contents.md"), "---\ntitle: Contents\nroute: /xhtml/contents/\n---\n\n[First](p-100-first.md#top) and [the cover](../cover.md).\n");
        File.WriteAllText(Path.Combine(pages, "xhtml", "p-100-first.md"), "---\noutputFileName: first\n---\n\nBack to the [contents](./p-010-contents.md).\n");
        File.WriteAllText(Path.Combine(pages, "cover.md"), "---\nroute: /\n---\nCover\n");
        await using var site = StaticSite.CreateBuilder().Build();

        var documents = site.MapMarkdownPages<MarkdownLayout>(pages);
        var output = Path.Combine(_directory, "dist");
        var written = await site.GenerateAsync(output);

        Assert.Equal(["/", "/xhtml/contents/", "/xhtml/first/"], documents.Select(document => document.Path.Value));
        Assert.Equal(["index.html", "xhtml/contents/index.html", "xhtml/first/index.html"], written.Order(StringComparer.Ordinal));
        Assert.Contains("<a href=\"/xhtml/first/#top\">First</a> and <a href=\"/\">the cover</a>", File.ReadAllText(Path.Combine(output, "xhtml", "contents", "index.html")));
        Assert.Contains("<a href=\"/xhtml/contents/\">contents</a>", File.ReadAllText(Path.Combine(output, "xhtml", "first", "index.html")));
    }

    [Theory]
    [InlineData("route: contents", "has to be a path that starts and ends with '/'")]
    [InlineData("route: /contents", "has to be a path that starts and ends with '/'")]
    [InlineData("route: /notes/{slug}/", "has to be a path that starts and ends with '/'")]
    [InlineData("route: /contents//", "has to be a path that starts and ends with '/'")]
    [InlineData("route: /contents/../", "has to be a path that starts and ends with '/'")]
    [InlineData("outputFileName: guide/contents", "has to be one name")]
    [InlineData("outputFileName: ..", "has to be one name")]
    [InlineData("route: /contents/\noutputFileName: contents", "has both 'route' and 'outputFileName'")]
    public void RefusesARouteThatIsNotAPagePath(string frontMatter, string expectedReason)
    {
        var error = Assert.Throws<InvalidOperationException>(() => MarkdownTree.Convert("guide/p-010.md", $"---\n{frontMatter}\n---\nText\n"));

        Assert.StartsWith("guide/p-010.md: ", error.Message, StringComparison.Ordinal);
        Assert.Contains(expectedReason, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindsTheRouteOfAFileWhoseNameALinkWritesPercentEncoded()
    {
        var pages = Path.Combine(_directory, "Pages");
        Directory.CreateDirectory(pages);
        File.WriteAllText(Path.Combine(pages, "my guide.md"), "---\nroute: /guide/\n---\nGuide\n");
        File.WriteAllText(Path.Combine(pages, "start.md"), "Read the [guide](my%20guide.md?from=start#top).\n");
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapMarkdownPages<MarkdownLayout>(pages);
        var output = Path.Combine(_directory, "dist");

        await site.GenerateAsync(output);

        Assert.Contains("<a href=\"/guide/?from=start#top\">guide</a>", File.ReadAllText(Path.Combine(output, "start", "index.html")));
    }

    [Fact]
    public async Task StopsWhenTwoFilesOfOneBuildHaveTheSameRoute()
    {
        var pages = Path.Combine(_directory, "Pages");
        Directory.CreateDirectory(pages);
        File.WriteAllText(Path.Combine(pages, "colophon-epub.md"), "---\nroute: /colophon/\n---\nE-book\n");
        File.WriteAllText(Path.Combine(pages, "colophon-print.md"), "---\nroute: /colophon/\n---\nPrint\n");
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapMarkdownPages<MarkdownLayout>(pages);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => site.GenerateAsync(Path.Combine(_directory, "dist")));

        Assert.Contains("colophon/index.html", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LetsFilesForDifferentTargetsShareARoute()
    {
        var pages = Path.Combine(_directory, "Pages");
        Directory.CreateDirectory(pages);
        File.WriteAllText(Path.Combine(pages, "colophon-epub.md"), "---\nroute: /colophon/\nexcludeIf: print\n---\nE-book\n");
        File.WriteAllText(Path.Combine(pages, "colophon-print.md"), "---\nroute: /colophon/\nincludeIf: print\n---\nPrint\n");
        var builder = StaticSite.CreateBuilder();
        builder.Target = "print";
        await using var site = builder.Build();

        var documents = site.MapMarkdownPages<MarkdownLayout>(pages);
        var output = Path.Combine(_directory, "dist");
        await site.GenerateAsync(output);

        Assert.Equal(["colophon-print.md"], documents.Select(document => document.SourceFile));
        Assert.Contains("Print", File.ReadAllText(Path.Combine(output, "colophon", "index.html")));
    }

    [Fact]
    public async Task ListsTheDocumentsByDisplayOrderAndThenBySourcePath()
    {
        var pages = Path.Combine(_directory, "Pages");
        Directory.CreateDirectory(pages);
        File.WriteAllText(Path.Combine(pages, "afterword.md"), "---\ndisplayOrder: 2147483647\n---\nAfterword\n");
        File.WriteAllText(Path.Combine(pages, "beta.md"), "Beta\n");
        File.WriteAllText(Path.Combine(pages, "alpha.md"), "Alpha\n");
        File.WriteAllText(Path.Combine(pages, "preface.md"), "---\ndisplayOrder: 10\n---\nPreface\n");
        await using var site = StaticSite.CreateBuilder().Build();

        var documents = site.MapMarkdownPages<MarkdownLayout>(pages);

        Assert.Equal(["preface.md", "afterword.md", "alpha.md", "beta.md"], documents.Select(document => document.SourceFile));
    }

    [Theory]
    [InlineData(null, new[] { "/both/", "/not-print/" })]
    [InlineData("epub", new[] { "/both/", "/epub-only/", "/not-print/", "/several/" })]
    [InlineData("PRINT", new[] { "/both/", "/print-only/", "/several/" })]
    public async Task MapsOnlyTheFilesThatAreForTheTargetOfTheSite(string? target, string[] expectedPaths)
    {
        var pages = Path.Combine(_directory, "Pages");
        Directory.CreateDirectory(pages);
        File.WriteAllText(Path.Combine(pages, "both.md"), "Both\n");
        File.WriteAllText(Path.Combine(pages, "epub-only.md"), "---\nincludeIf: epub\n---\nEPUB\n");
        File.WriteAllText(Path.Combine(pages, "print-only.md"), "---\nincludeIf: print\n---\nPrint\n");
        File.WriteAllText(Path.Combine(pages, "not-print.md"), "---\nexcludeIf: print\n---\nNot print\n");
        File.WriteAllText(Path.Combine(pages, "several.md"), "---\nincludeIf: [epub, print]\n---\nSeveral\n");
        var builder = StaticSite.CreateBuilder();
        builder.Target = target;
        await using var site = builder.Build();

        var documents = site.MapMarkdownPages<MarkdownLayout>(pages);
        var written = await site.GenerateAsync(Path.Combine(_directory, "dist"));

        Assert.Equal(expectedPaths, documents.Select(document => document.Path.Value));
        Assert.Equal(expectedPaths.Length, written.Count);
    }
}

public sealed class MarkdownLayout : ComponentBase
{
    [Parameter, EditorRequired]
    public MarkdownDocument Document { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "title");
        builder.AddContent(1, Document.Title);
        builder.CloseElement();
        builder.OpenElement(2, "body");
        builder.AddAttribute(3, "class", Document.Metadata.GetString("class"));
        builder.AddMarkupContent(4, Document.Html);
        builder.CloseElement();
    }
}
