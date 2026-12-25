using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SwiboStyle.Ssg.Tests.SamplePages.Notes;

namespace SwiboStyle.Ssg.Tests;

public sealed class StaticSiteTests : IDisposable
{
    private const string RootNamespace = "SwiboStyle.Ssg.Tests";

    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-ssg-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task MapsTheRoutedComponentsOfADirectoryAsPages()
    {
        await using var site = SiteWithNotes("first", "second");
        site.MapPages("/", "SamplePages/", typeof(NotePage).Assembly, RootNamespace);

        var written = await site.GenerateAsync(_directory);

        Assert.Equal(
            [
                "api2-docs/index.html",
                "archive/2001/index.html",
                "archive/2002/index.html",
                "archive/by-year/2001/index.html",
                "archive/by-year/2002/index.html",
                "archive/all.html",
                "guide/getting-started/index.html",
                "guide/index.html",
                "index.html",
                "manual/intro/index.html",
                "manual/setup/first-steps/index.html",
                "404.html",
                "notes/first/index.html",
                "notes/second/index.html",
            ],
            written);
        Assert.Equal("<!DOCTYPE html>\nsecond of 2", Read("notes/second/index.html"));
        Assert.Equal("<!DOCTYPE html>\nsetup/first-steps", Read("manual/setup/first-steps/index.html"));
    }

    [Fact]
    public async Task MapsADirectoryBelowThePagesAndUnderAPathPrefix()
    {
        await using var site = SiteWithNotes("first");
        site.MapPages("/guide/", "SamplePages/Guide", typeof(NotePage).Assembly, RootNamespace)
            .MapPages("/docs/", "PrefixedPages", typeof(NotePage).Assembly, RootNamespace);

        Assert.Equal(
            ["guide/getting-started/index.html", "guide/index.html", "docs/index.html"],
            await site.GenerateAsync(_directory));
    }

    [Fact]
    public async Task TakesTheRootNamespaceFromTheAssemblyName()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapPages("/docs/", "PrefixedPages/", typeof(NotePage).Assembly);

        Assert.Equal(["docs/index.html"], await site.GenerateAsync(_directory));
    }

    [Theory]
    [InlineData("/", "OtherDirectoryPages/", "'/guide/'")]
    [InlineData("/", "ParameterDirectoryPages/", "without a parameter")]
    [InlineData("/", "OtherNamePages/", "'/overview/'")]
    [InlineData("/", "NamedIndexPages/", "'/guide/'")]
    [InlineData("/", "DeeperPages/", "'/overview/'")]
    [InlineData("/", "SecondRoutePages/", "'/elsewhere/'")]
    [InlineData("/", "PrefixedPages/", "'/'")]
    [InlineData("/site/", "PrefixedPages/", "'/site/'")]
    public async Task RejectsAComponentThatIsNotWhereItsRouteSays(string pathPrefix, string directory, string expectedInMessage)
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapPages(pathPrefix, directory, typeof(NotePage).Assembly, RootNamespace);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => site.GenerateAsync(_directory));

        Assert.Contains(expectedInMessage, exception.Message);
        Assert.Contains(RootNamespace + "." + directory.TrimEnd('/'), exception.Message);
    }

    [Fact]
    public async Task RejectsARouteWithParametersThatHasNoStaticPaths()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapPages("/", "NoStaticPathsPages/", typeof(NotePage).Assembly, RootNamespace);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => site.GenerateAsync(_directory));

        Assert.Contains(nameof(IStaticPaths), exception.Message);
        Assert.Contains("/{id}/", exception.Message);
    }

    [Fact]
    public async Task MapsOneComponentWithTheGivenValuesInsteadOfItsStaticPaths()
    {
        await using var site = SiteWithNotes("first", "second");
        site.MapPage<NotePage>([new RouteValues { ["Slug"] = "given" }])
            .MapPage<RoutedNote>([new RouteValues { ["slug"] = "plain" }])
            .MapPage<RoutedArticle>([new RouteValues { ["slug"] = "both", ["year"] = "2001" }]);

        Assert.Equal(
            ["notes/given/index.html", "notes/plain/index.html", "articles/both/index.html", "archive/2001/both/index.html"],
            await site.GenerateAsync(Path.Combine(_directory, "given")));
        Assert.Equal("<!DOCTYPE html>\ngiven of 2", Read("given/notes/given/index.html"));
    }

    [Fact]
    public async Task MapsOneComponentWithItsOwnStaticPathsWithoutCheckingItsLocation()
    {
        await using var site = SiteWithNotes("first", "second");
        site.MapPage<NotePage>().MapPage<SecondRoutePages.Overview>().MapPage(Page.Create<Greeting>("/hello/"));

        Assert.Equal(
            ["notes/first/index.html", "notes/second/index.html", "overview/index.html", "elsewhere/index.html", "hello/index.html"],
            await site.GenerateAsync(_directory));
    }

    [Fact]
    public async Task RejectsOneComponentWithoutARouteOrWithoutValuesForItsParameters()
    {
        await using var site = StaticSite.CreateBuilder().Build();

        Assert.Throws<ArgumentException>(() => site.MapPage<Greeting>());
        await Assert.ThrowsAsync<InvalidOperationException>(() => site.MapPage<RoutedNote>().GenerateAsync(_directory));
    }

    [Fact]
    public async Task WritesGeneratedOutputsAsTextOrBytesAndSkipsNull()
    {
        byte[] bytes = [0, 159, 255];
        await using var site = StaticSite.CreateBuilder().Build();
        site.Map("/text.txt", _ => "駅 text")
            .Map("/data.bin", _ => bytes)
            .Map("/nothing.txt", _ => (SiteContent?)null)
            .Map("/later/", async context =>
            {
                await Task.Yield();
                return context.Path.Value;
            });

        var written = await site.GenerateAsync(_directory);

        Assert.Equal(["text.txt", "data.bin", "later/index.html"], written);
        Assert.Equal(Encoding.UTF8.GetBytes("駅 text"), File.ReadAllBytes(Path.Combine(_directory, "text.txt")));
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_directory, "data.bin")));
        Assert.Equal("/later/", Read("later/index.html"));
        Assert.False(File.Exists(Path.Combine(_directory, "nothing.txt")));
    }

    [Fact]
    public async Task WritesPagesAsUtf8WithoutAByteOrderMark()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapPage<SamplePages.Index>();

        await site.GenerateAsync(_directory);

        Assert.Equal(Encoding.UTF8.GetBytes("<!DOCTYPE html>\nhome こんにちは"), File.ReadAllBytes(Path.Combine(_directory, "index.html")));
    }

    [Fact]
    public async Task ShowsEveryRouteToGeneratedOutputsWhereverTheyAreMapped()
    {
        var source = SourceDirectory(("images/figure.svg", "<svg/>"));
        IReadOnlyList<SiteRoute>? routes = null;
        await using var site = SiteWithNotes("first");
        site.Map("/routes.txt", context =>
            {
                routes = context.Routes;
                return (SiteContent?)null;
            })
            .MapPage<NotePage>()
            .MapPage<SamplePages.NotFound>()
            .MapFiles("/assets/", source);

        await site.GenerateAsync(_directory);

        Assert.NotNull(routes);
        Assert.Equal(["/routes.txt", "/notes/first/", "/404.html", "/assets/images/figure.svg"], routes.Select(route => route.Path.Value));
        Assert.Equal(
            [SiteRouteKind.Generated, SiteRouteKind.Page, SiteRouteKind.Page, SiteRouteKind.File],
            routes.Select(route => route.Kind));
        Assert.Equal([null, typeof(NotePage), typeof(SamplePages.NotFound), null], routes.Select(route => route.Component));
        Assert.Equal("first", routes[1].Parameters["slug"]);
        Assert.Empty(routes[1].Metadata);
        Assert.Equal("false", routes[2].Metadata["sitemap"]);
        Assert.Equal("Not found", routes[2].Metadata["title"]);
        Assert.Empty(routes[0].Parameters);
        Assert.Empty(routes[3].Metadata);
    }

    [Fact]
    public async Task RejectsTwoMetadataWithTheSameNameOnOneComponent()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapPage<DuplicateMetadataPages.Index>();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => site.GenerateAsync(_directory));

        Assert.Contains("'title'", exception.Message);
    }

    [Fact]
    public async Task CopiesIncludedFilesAndSkipsNamesThatAreNeverServed()
    {
        var source = SourceDirectory(
            ("robots.txt", "robots"),
            ("images/figure.svg", "<svg/>"),
            ("notes/draft.md", "draft"),
            (".env", "secret"),
            ("images/AGENTS.md", "instructions"));
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapFiles("/", source, file => !file.EndsWith(".md", StringComparison.Ordinal));
        site.MapFiles("/copy/", source);

        var written = await site.GenerateAsync(Path.Combine(_directory, "output"));

        Assert.Equal(
            ["images/figure.svg", "robots.txt", "copy/images/figure.svg", "copy/notes/draft.md", "copy/robots.txt"],
            written);
        Assert.Equal("<svg/>", Read("output/copy/images/figure.svg"));
        Assert.False(File.Exists(Path.Combine(_directory, "output", ".env")));
    }

    [Theory]
    [InlineData("print", new[] { "fonts/body.ttf", "notes/deep/more.txt", "robots.txt", "style/book.css", "style/print.css" })]
    [InlineData("epub", new[] { "notes/deep/more.txt", "robots.txt", "style/book.css" })]
    [InlineData(null, new[] { "notes/deep/more.txt", "robots.txt", "style/book.css" })]
    public async Task AMappingThatNamesFilesDecidesAboutThemInEitherOrder(string? target, string[] expected)
    {
        var source = SourceDirectory(
            ("robots.txt", "robots"),
            ("style/book.css", "book"),
            ("style/print.css", "print"),
            ("fonts/body.ttf", "font"),
            ("notes/draft.md", "draft"),
            ("notes/deep/more.txt", "more"),
            ("Page.razor", "page"));
        var builder = StaticSite.CreateBuilder();
        builder.Target = target;
        await using var site = builder.Build();
        await using var reversed = builder.Build();
        await using var byDirectory = builder.Build();
        site.MapFiles("/", source).Exclude("**/*.md", "*.razor");
        site.MapFiles("/", source).Include("fonts/**", "/style/print.cs?").IncludeIf("print");
        reversed.MapFiles("/", source).Include("fonts/**", "/style/print.cs?").IncludeIf("print");
        reversed.MapFiles("/", source).Exclude("**/*.md", "*.razor");

        Assert.Equal(expected, (await site.GenerateAsync(Path.Combine(_directory, "output"))).Order(StringComparer.Ordinal));
        byDirectory.MapFiles("/fonts/", Path.Combine(source, "fonts")).IncludeIf("print");
        byDirectory.MapFiles("/", source).Exclude("**/*.md", "*.razor");
        byDirectory.MapFiles("/", source).Include("style/print.css").IncludeIf("print");

        Assert.Equal(expected, (await reversed.GenerateAsync(Path.Combine(_directory, "reversed"))).Order(StringComparer.Ordinal));
        Assert.Equal(expected, (await byDirectory.GenerateAsync(Path.Combine(_directory, "by-directory"))).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task PatternsMatchWholeRelativePathsAndTargetsCanBeLeftOut()
    {
        var source = SourceDirectory(("a.txt", "a"), ("sub/a.txt", "a"), ("sub/b.txt", "b"), ("sub/deep/a.txt", "a"), ("A.TXT", "upper"));
        var builder = StaticSite.CreateBuilder();
        builder.Target = "print";
        await using var site = builder.Build();
        site.MapFiles("/one/", source).Include("*.txt");
        site.MapFiles("/all/", source).Include("**/a.txt");
        site.MapFiles("/under/", source).Include("sub/**").Exclude("sub/*/**");
        site.MapFiles("/not-print/", source).ExcludeIf("print");

        var written = await site.GenerateAsync(Path.Combine(_directory, "output"));

        Assert.Equal(
            ["all/a.txt", "all/sub/a.txt", "all/sub/deep/a.txt", "one/a.txt", "under/sub/a.txt", "under/sub/b.txt"],
            written.Order(StringComparer.Ordinal));
        Assert.Throws<ArgumentException>(() => site.MapFiles("/", source).Include(""));

        await using var twice = StaticSite.CreateBuilder().Build();
        twice.MapFiles("/", source).Include("*.txt");
        twice.MapFiles("/", source).Include("a.*").IncludeIf("print");
        var unclear = await Assert.ThrowsAsync<InvalidOperationException>(() => twice.GenerateAsync(Path.Combine(_directory, "twice")));
        Assert.StartsWith("More than one mapping copies the file", unclear.Message, StringComparison.Ordinal);
        Assert.Contains("to '/a.txt'", unclear.Message, StringComparison.Ordinal);

        await using var whole = StaticSite.CreateBuilder().Build();
        whole.MapFiles("/", source);
        whole.MapFiles("/", source).ExcludeIf("print");
        var same = await Assert.ThrowsAsync<InvalidOperationException>(() => whole.GenerateAsync(Path.Combine(_directory, "whole")));
        Assert.StartsWith("More than one mapping copies the file", same.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RejectsAMissingSourceDirectory()
    {
        await using var site = StaticSite.CreateBuilder().Build();
        site.MapFiles("/", Path.Combine(_directory, "missing"));

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => site.GenerateAsync(_directory));
    }

    [Fact]
    public async Task RejectsTwoRoutesOfAnyKindWrittenToTheSameFile()
    {
        var source = SourceDirectory(("index.html", "copied"), ("feed.xml", "copied"));
        var output = Path.Combine(_directory, "output");
        await using var pageAndFile = StaticSite.CreateBuilder().Build();
        await using var generatedAndFile = StaticSite.CreateBuilder().Build();
        await using var pageAndGenerated = StaticSite.CreateBuilder().Build();
        pageAndFile.MapPage<SamplePages.Index>().MapFiles("/", source);
        generatedAndFile.MapFiles("/", source);
        generatedAndFile.Map("/feed.xml", _ => "generated");
        pageAndGenerated.Map("/index.html", _ => "generated").MapPage<SamplePages.Index>();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => pageAndFile.GenerateAsync(output));
        await Assert.ThrowsAsync<InvalidOperationException>(() => generatedAndFile.GenerateAsync(output));
        await Assert.ThrowsAsync<InvalidOperationException>(() => pageAndGenerated.GenerateAsync(output));

        Assert.Contains("'index.html'", exception.Message);
        Assert.Contains("a page and a copied file", exception.Message);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public async Task GivesTheSameServicesToComponentsStaticPathsAndGeneratedOutputs()
    {
        var library = new NoteLibrary(["only"]);
        NoteLibrary? seen = null;
        var builder = StaticSite.CreateBuilder();
        builder.Services.AddSingleton(library);
        await using var site = builder.Build();
        site.MapPage<NotePage>().Map("/seen.txt", context =>
        {
            seen = context.Services.GetRequiredService<NoteLibrary>();
            return "seen";
        });

        await site.GenerateAsync(_directory);

        Assert.Same(library, seen);
        Assert.Equal("<!DOCTYPE html>\nonly of 1", Read("notes/only/index.html"));
    }

    [Fact]
    public async Task ReadsStaticPathsOnlyWhenTheSiteIsGenerated()
    {
        var slugs = new List<string>();
        var builder = StaticSite.CreateBuilder();
        builder.Services.AddSingleton(new NoteLibrary(slugs));
        await using var site = builder.Build();
        site.MapPage<NotePage>();
        slugs.Add("late");

        Assert.Equal(["notes/late/index.html"], await site.GenerateAsync(_directory));
    }

    [Theory]
    [InlineData("guide")]
    [InlineData("/guide")]
    [InlineData("/../")]
    public async Task RejectsPathPrefixesThatAreNotDirectoryStylePaths(string pathPrefix)
    {
        await using var site = StaticSite.CreateBuilder().Build();

        Assert.Throws<ArgumentException>(() => site.MapPages(pathPrefix, "SamplePages/", typeof(NotePage).Assembly));
        Assert.Throws<ArgumentException>(() => site.MapFiles(pathPrefix, _directory));
    }

    [Fact]
    public void RouteValuesIgnoreTheCaseOfNames()
        => Assert.Equal("a", new RouteValues { ["slug"] = "a" }["Slug"]);

    private static StaticSite SiteWithNotes(params string[] slugs)
    {
        var builder = StaticSite.CreateBuilder();
        builder.Services.AddSingleton(new NoteLibrary(slugs));
        return builder.Build();
    }

    private string SourceDirectory(params (string File, string Text)[] files)
    {
        var source = Path.Combine(_directory, "source");
        foreach (var (file, text) in files)
        {
            var path = Path.Combine(source, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        return source;
    }

    private string Read(string relativeFile)
        => File.ReadAllText(Path.Combine(_directory, relativeFile.Replace('/', Path.DirectorySeparatorChar)));

    [Fact]
    public async Task LeavesTheMarkdownMarkOfAFileNameOutOfTheRoute()
    {
        var output = Directory.CreateTempSubdirectory("swibo-md-razor-").FullName;
        try
        {
            await using var site = StaticSite.CreateBuilder().Build();
            site.MapPages("/", "MarkdownRazorPages/", typeof(NotePage).Assembly, RootNamespace);

            Assert.Equal(["notes/side-note/index.html"], await site.GenerateAsync(output));
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    [Theory]
    [InlineData(null, new[] { "always/index.html", "not-print/index.html" })]
    [InlineData("Epub", new[] { "always/index.html", "epub-only/index.html", "not-print/index.html" })]
    [InlineData("print", new[] { "always/index.html" })]
    public async Task MapsOnlyTheComponentsThatAreForTheTargetOfTheSite(string? target, string[] expectedFiles)
    {
        var builder = StaticSite.CreateBuilder();
        builder.Target = target;
        await using var site = builder.Build();
        site.MapPages("/", "TargetPages/", typeof(NotePage).Assembly, RootNamespace);

        Assert.Equal(expectedFiles, await site.GenerateAsync(_directory));
    }

    [Theory]
    [InlineData("epub", "for the e-book")]
    [InlineData("print", "for print")]
    public async Task LetsTwoComponentsForDifferentTargetsBeTheSamePage(string target, string expected)
    {
        var builder = StaticSite.CreateBuilder();
        builder.Target = target;
        await using var site = builder.Build();
        site.MapPages("/", "SharedRoutePages/", typeof(NotePage).Assembly, RootNamespace);

        Assert.Equal(["colophon/index.html"], await site.GenerateAsync(_directory));
        Assert.Contains(expected, File.ReadAllText(Path.Combine(_directory, "colophon", "index.html")));
    }

    [Fact]
    public async Task StillChecksTheNameOfAComponentThatNamesNoTargetAndTheDirectoryOfOneThatDoes()
    {
        var builder = StaticSite.CreateBuilder();
        builder.Target = "print";
        await using var misnamed = builder.Build();
        misnamed.MapPages("/", "MisnamedPages/", typeof(NotePage).Assembly, RootNamespace);
        await using var misplaced = builder.Build();
        misplaced.MapPages("/", "MisplacedTargetPages/", typeof(NotePage).Assembly, RootNamespace);

        var name = await Assert.ThrowsAsync<InvalidOperationException>(() => misnamed.GenerateAsync(_directory));
        var place = await Assert.ThrowsAsync<InvalidOperationException>(() => misplaced.GenerateAsync(_directory));

        Assert.Contains("needs the route '/colophon/'", name.Message, StringComparison.Ordinal);
        Assert.Contains("needs a route that starts with '/inner/'", place.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadsTheBuildConfigurationOfAnAssembly()
        => Assert.Contains(BuildConfiguration.Of(typeof(NotePage).Assembly), new[] { "Debug", "Release" });
}
