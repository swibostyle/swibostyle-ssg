using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace SwiboStyle.Ssg.Tests;

public sealed class SitePreviewTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "swibo-preview-" + Guid.NewGuid().ToString("N"));
    private readonly CancellationTokenSource _stopping = new();
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(10) };

    public SitePreviewTests()
    {
        Directory.CreateDirectory(Sources);
    }

    private string Sources => Path.Combine(_directory, "src");

    private string Output => Path.Combine(_directory, "dist");

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
        _client.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void IsRequestedWhenTheFirstArgumentIsServe()
    {
        Assert.True(SitePreview.IsRequested(["serve"]));
        Assert.True(SitePreview.IsRequested(["serve", "--port", "8080"]));
        Assert.False(SitePreview.IsRequested([]));
        Assert.False(SitePreview.IsRequested(["book.epub"]));
        Assert.False(SitePreview.IsRequested(["build", "serve"]));
    }

    [Fact]
    public async Task RunsTheBuildOnceWithoutServe()
    {
        var builds = 0;

        var exit = await SitePreview.RunAsync([], () =>
        {
            builds++;
            return Task.FromResult(Output);
        });

        Assert.Equal(0, exit);
        Assert.Equal(1, builds);
    }

    [Theory]
    [InlineData("serve", "--port")]
    [InlineData("serve", "--port", "zero")]
    [InlineData("serve", "--port", "70000")]
    [InlineData("serve", "extra")]
    public async Task RefusesArgumentsItDoesNotUnderstand(params string[] args)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => SitePreview.RunAsync(args, () => Task.FromResult(Output)));
    }

    [Fact]
    public async Task ServesTheFilesOfADirectory()
    {
        Write("index.txt", "home");
        Write("guide/index.txt", "guide");
        Write("style.css", "p { color: red }");
        var origin = await ServeAsync(CopyAsHtml);

        var home = await _client.GetAsync(origin + "/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Equal("text/html", home.Content.Headers.ContentType!.MediaType);
        Assert.Contains("<p>home</p>", await home.Content.ReadAsStringAsync());
        Assert.Contains("<p>guide</p>", await _client.GetStringAsync(origin + "/guide/"));

        var withoutSlash = await _client.GetAsync(origin + "/guide");
        Assert.Equal("/guide/", withoutSlash.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Contains("<p>guide</p>", await withoutSlash.Content.ReadAsStringAsync());

        var style = await _client.GetAsync(origin + "/style.css");
        Assert.Equal("text/css", style.Content.Headers.ContentType!.MediaType);
        Assert.Equal("p { color: red }", await style.Content.ReadAsStringAsync());
        Assert.Equal("*", style.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task AnswersNotFoundWithThePageOfTheSiteWhenItHasOne()
    {
        Write("index.txt", "home");
        var origin = await ServeAsync(CopyAsHtml);

        var plain = await _client.GetAsync(origin + "/missing/");
        Assert.Equal(HttpStatusCode.NotFound, plain.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(origin + "/%2e%2e/src/index.txt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(origin + "/C:/Windows/win.ini")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(origin + "/..%5Csrc%5Cindex.txt")).StatusCode);

        Write("404.txt", "no such page");
        var own = await WaitForAsync(origin + "/missing/", body => body.Contains("no such page", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.NotFound, own.StatusCode);
    }

    [Fact]
    public async Task BuildsAgainWhenASourceChangesAndTellsOpenPages()
    {
        Write("index.txt", "before");
        var origin = await ServeAsync(CopyAsHtml);
        var first = await _client.GetStringAsync(origin + "/");
        Assert.Contains("<p>before</p>", first);
        Assert.Contains("new EventSource(\"/__preview/events\")", first);

        using var events = await _client.GetAsync(origin + "/__preview/events", HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal("text/event-stream", events.Content.Headers.ContentType!.MediaType);
        using var reader = new StreamReader(await events.Content.ReadAsStreamAsync());
        var served = await NextEventAsync(reader);
        Assert.Contains($"var seen = \"{served}\"", first);

        Write("index.txt", "after");

        Assert.NotEqual(served, await NextEventAsync(reader));
        Assert.Contains("<p>after</p>", await _client.GetStringAsync(origin + "/"));
    }

    [Fact]
    public async Task ShowsAFailedBuildInPlaceOfEveryPageUntilItIsFixed()
    {
        Write("index.txt", "fine");
        var origin = await ServeAsync(() => File.Exists(Path.Combine(Sources, "broken.txt"))
            ? throw new InvalidOperationException("the chapter has a dead link")
            : CopyAsHtml());

        Write("broken.txt", "");
        var failed = await WaitForAsync(origin + "/", body => body.Contains("the chapter has a dead link", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Contains("new EventSource", await failed.Content.ReadAsStringAsync());

        File.Delete(Path.Combine(Sources, "broken.txt"));
        var mended = await WaitForAsync(origin + "/", body => body.Contains("<p>fine</p>", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.OK, mended.StatusCode);
    }

    [Fact]
    public async Task DoesNotBuildAgainForItsOwnOutputOrForBuildProducts()
    {
        Write("index.txt", "home");
        var builds = 0;
        var origin = await ServeAsync(
            () =>
            {
                builds++;
                return CopyAsHtml();
            },
            watch: _directory);
        await _client.GetStringAsync(origin + "/");
        await Task.Delay(500);
        var before = builds;

        File.WriteAllText(Path.Combine(Output, "extra.html"), "written by something else");
        Directory.CreateDirectory(Path.Combine(_directory, "obj"));
        File.WriteAllText(Path.Combine(_directory, "obj", "cache.txt"), "");
        Directory.CreateDirectory(Path.Combine(_directory, ".git"));
        File.WriteAllText(Path.Combine(_directory, ".git", "index"), "");
        File.WriteAllText(Path.Combine(Sources, "Page.razor"), "");
        await Task.Delay(1000);

        Assert.Equal(before, builds);
    }

    [Fact]
    public async Task DoesNotBuildAgainForWhatAFailingBuildWroteBeforeAnyBuildSucceeded()
    {
        Write("index.txt", "home");
        var builds = 0;
        var origin = await ServeAsync(
            async () =>
            {
                builds++;
                await CopyAsHtml();
                throw new InvalidOperationException("a later page fails");
            },
            watch: _directory);
        await Task.Delay(600);
        Write("index.txt", "edited");
        await WaitForAsync(origin + "/", _ => builds >= 2);
        await Task.Delay(1500);

        Assert.Equal(2, builds);
    }

    [Fact]
    public async Task ServesTheFilesInsideAnEpubAndTheEpubItself()
    {
        var epub = Path.Combine(_directory, "out", "book.epub");
        var origin = await ServeAsync(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(epub)!);
            File.Delete(epub);
            using var archive = ZipFile.Open(epub, ZipArchiveMode.Create);
            Add(archive, "mimetype", "application/epub+zip");
            Add(archive, "META-INF/container.xml", """<container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="item/package.opf" media-type="application/oebps-package+xml"/></rootfiles></container>""");
            Add(archive, "item/package.opf", """<package xmlns="http://www.idpf.org/2007/opf" version="3.0"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>A Sample &amp; Book</dc:title></metadata><manifest><item id="c1" href="xhtml/chapter-1.xhtml" media-type="application/xhtml+xml"/><item id="c2" href="xhtml/chapter%202.xhtml" media-type="application/xhtml+xml"/></manifest><spine><itemref idref="c2"/><itemref idref="c1"/></spine></package>""");
            Add(archive, "item/xhtml/chapter-1.xhtml", Chapter("One", File.ReadAllText(Path.Combine(Sources, "one.txt"))));
            Add(archive, "item/xhtml/chapter 2.xhtml", Chapter("Two", "second"));
            Add(archive, "item/xhtml/empty.xhtml", """<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Empty</title></head><body /></html>""");
            return Task.FromResult(epub);
        }, () => Write("one.txt", "first"));

        var index = await _client.GetStringAsync(origin + "/");
        Assert.Contains("<h1>A Sample &amp; Book</h1>", index);
        Assert.True(
            index.IndexOf("href=\"/item/xhtml/chapter%202.xhtml\">Two</a>", StringComparison.Ordinal)
            < index.IndexOf("href=\"/item/xhtml/chapter-1.xhtml\">One</a>", StringComparison.Ordinal));
        Assert.Contains("href=\"/book.epub\"", index);

        var chapter = await _client.GetAsync(origin + "/item/xhtml/chapter-1.xhtml");
        Assert.Equal("application/xhtml+xml", chapter.Content.Headers.ContentType!.MediaType);
        var document = XDocument.Parse(await chapter.Content.ReadAsStringAsync());
        Assert.Contains("first", document.Root!.Value);
        Assert.Contains("EventSource", document.Root.Value);
        Assert.Contains("second", await _client.GetStringAsync(origin + "/item/xhtml/chapter%202.xhtml"));

        var empty = XDocument.Parse(await _client.GetStringAsync(origin + "/item/xhtml/empty.xhtml"));
        Assert.Contains("EventSource", empty.Root!.Value);

        var package = await _client.GetAsync(origin + "/item/package.opf");
        Assert.Equal("application/oebps-package+xml", package.Content.Headers.ContentType!.MediaType);
        Assert.DoesNotContain("EventSource", await package.Content.ReadAsStringAsync());

        var book = await _client.GetAsync(origin + "/book.epub");
        Assert.Equal("application/epub+zip", book.Content.Headers.ContentType!.MediaType);
        Assert.Equal(File.ReadAllBytes(epub), await book.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(origin + "/item/xhtml/chapter-3.xhtml")).StatusCode);

        Write("one.txt", "rewritten");
        await WaitForAsync(origin + "/item/xhtml/chapter-1.xhtml", body => body.Contains("rewritten", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RefusesABuildThatReturnsNeitherADirectoryNorAnEpub()
    {
        Write("notes.txt", "");
        var origin = await ServeAsync(() => Task.FromResult(Path.Combine(Sources, "notes.txt")));

        var response = await _client.GetAsync(origin + "/");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("is neither", await response.Content.ReadAsStringAsync());
    }

    private static string Chapter(string title, string text)
        => $"""<html xmlns="http://www.w3.org/1999/xhtml"><head><title>{title}</title></head><body><p>{text}</p></body></html>""";

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var stream = archive.CreateEntry(name).Open();
        stream.Write(Encoding.UTF8.GetBytes(content));
    }

    private static async Task<string> NextEventAsync(StreamReader reader)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (await reader.ReadLineAsync(patience.Token) is { } line)
        {
            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                return line["data: ".Length..];
            }
        }

        throw new InvalidOperationException("The event stream ended.");
    }

    private void Write(string name, string content)
    {
        var file = Path.Combine(Sources, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>A build for the tests: every <c>.txt</c> source becomes an HTML page, and every other file is copied.</summary>
    private Task<string> CopyAsHtml()
    {
        if (Directory.Exists(Output))
        {
            Directory.Delete(Output, recursive: true);
        }

        foreach (var source in Directory.EnumerateFiles(Sources, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(Output, Path.GetRelativePath(Sources, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (Path.GetExtension(source) == ".txt")
            {
                File.WriteAllText(Path.ChangeExtension(target, ".html"), $"<html><body><p>{File.ReadAllText(source)}</p></body></html>");
            }
            else
            {
                File.Copy(source, target);
            }
        }

        return Task.FromResult(Output);
    }

    private async Task<string> ServeAsync(Func<Task<string>> build, Action? prepare = null, string? watch = null)
    {
        prepare?.Invoke();
        int port;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }

        var origin = $"http://localhost:{port}";
        var running = SitePreview.RunAsync(["serve", "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture)], build, watch ?? Sources, _stopping.Token);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (running.IsCompleted)
            {
                await running;
            }

            try
            {
                using var response = await _client.GetAsync(origin + "/__preview/events", HttpCompletionOption.ResponseHeadersRead);
                return origin;
            }
            catch (HttpRequestException)
            {
                await Task.Delay(50);
            }
        }

        throw new InvalidOperationException("The preview did not start.");
    }

    private async Task<HttpResponseMessage> WaitForAsync(string url, Func<string, bool> arrived)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var response = await _client.GetAsync(url);
            if (arrived(await response.Content.ReadAsStringAsync()))
            {
                return response;
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException($"'{url}' did not change in time.");
    }
}
