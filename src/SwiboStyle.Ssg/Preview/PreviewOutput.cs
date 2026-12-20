using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SwiboStyle.Ssg;

/// <summary>
/// What a build wrote, as the preview serves it: the files of a directory, or the files inside an EPUB.
/// </summary>
internal abstract partial class PreviewOutput
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".htm"] = "text/html; charset=utf-8",
        [".xhtml"] = "application/xhtml+xml; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".xml"] = "application/xml; charset=utf-8",
        [".opf"] = "application/oebps-package+xml; charset=utf-8",
        [".ncx"] = "application/x-dtbncx+xml; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".ico"] = "image/x-icon",
        [".otf"] = "font/otf",
        [".ttf"] = "font/ttf",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".mp3"] = "audio/mpeg",
        [".m4a"] = "audio/mp4",
        [".mp4"] = "video/mp4",
        [".wasm"] = "application/wasm",
        [".pdf"] = "application/pdf",
        [".epub"] = "application/epub+zip",
    };

    /// <summary>The full path of what the build wrote, which is not watched for changes.</summary>
    public abstract string Location { get; }

    /// <summary>Reads what a build wrote at <paramref name="path"/>: a directory, or an EPUB file.</summary>
    /// <exception cref="InvalidOperationException">The path is neither.</exception>
    public static PreviewOutput Load(string path)
    {
        var full = Path.GetFullPath(path);
        if (Directory.Exists(full))
        {
            return new DirectoryOutput(full);
        }

        return File.Exists(full) && Path.GetExtension(full).Equals(".epub", StringComparison.OrdinalIgnoreCase)
            ? new EpubOutput(full)
            : throw new InvalidOperationException($"The build has to return the directory or the EPUB file it wrote, and '{path}' is neither.");
    }

    /// <summary>Answers the request for <paramref name="path"/>, which starts with <c>/</c> and is already decoded.</summary>
    public abstract PreviewResponse Find(string path);

    protected static PreviewResponse Served(string name, byte[] content)
        => new(200, ContentTypes.GetValueOrDefault(Path.GetExtension(name), "application/octet-stream"), content);

    protected static PreviewResponse NotFound(string path)
        => Html(404, "Not found", $"<p>Nothing is written at <code>{WebUtility.HtmlEncode(path)}</code>.</p>");

    protected static PreviewResponse Html(int status, string title, string body)
        => new(status, ContentTypes[".html"], Encoding.UTF8.GetBytes(
            $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{WebUtility.HtmlEncode(title)}}</title>
            <style>body{font:16px/1.6 system-ui,sans-serif;margin:2rem auto;max-width:44rem;padding:0 1rem}pre{white-space:pre-wrap;background:#f4f4f4;padding:1rem}li{margin:.2rem 0}</style>
            </head>
            <body>
            <h1>{{WebUtility.HtmlEncode(title)}}</h1>
            {{body}}
            </body>
            </html>
            """));

    /// <summary>The page shown in place of everything while the last build has failed.</summary>
    public static PreviewResponse Failure(Exception error)
        => Html(500, "The build failed", $"<pre>{WebUtility.HtmlEncode(error.ToString())}</pre>");

    private static bool IsSafe(string path) => !path.Split('/').Contains("..") && path.IndexOfAny(['\\', ':', '\0']) < 0;

    private sealed class DirectoryOutput(string root) : PreviewOutput
    {
        public override string Location => root;

        public override PreviewResponse Find(string path)
        {
            if (!IsSafe(path))
            {
                return NotFound(path);
            }

            var relative = path.TrimStart('/');
            if (relative.Length > 0 && !relative.EndsWith('/') && Existing(relative + "/index.html") is not null)
            {
                return new(301, ContentTypes[".txt"], []) { Location = "/" + string.Join('/', relative.Split('/').Select(Uri.EscapeDataString)) + "/" };
            }

            string[] candidates = relative.Length == 0 || relative.EndsWith('/')
                ? [relative + "index.html"]
                : [relative, relative + ".html"];
            foreach (var candidate in candidates)
            {
                if (Existing(candidate) is { } file)
                {
                    return Served(file, File.ReadAllBytes(file));
                }
            }

            var notFound = Path.Combine(root, "404.html");
            return File.Exists(notFound)
                ? new(404, ContentTypes[".html"], File.ReadAllBytes(notFound))
                : NotFound(path);
        }

        /// <summary>The file of the output at a relative path, when there is one and it is inside the output.</summary>
        private string? Existing(string relative)
        {
            var file = Path.GetFullPath(Path.Join(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            return file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(file) ? file : null;
        }
    }

    private sealed partial class EpubOutput : PreviewOutput
    {
        private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";
        private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";
        private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

        private readonly string _file;
        private readonly byte[] _epub;
        private readonly Dictionary<string, byte[]> _entries = new(StringComparer.Ordinal);
        private readonly byte[] _index;

        public EpubOutput(string file)
        {
            _file = file;
            _epub = File.ReadAllBytes(file);
            using var archive = new ZipArchive(new MemoryStream(_epub), ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                using var content = new MemoryStream();
                using (var source = entry.Open())
                {
                    source.CopyTo(content);
                }

                _entries[entry.FullName] = content.ToArray();
            }

            _index = Index();
        }

        public override string Location => _file;

        public override PreviewResponse Find(string path)
        {
            var name = path.TrimStart('/');
            if (name.Length == 0)
            {
                return new(200, ContentTypes[".html"], _index);
            }

            if (name == Path.GetFileName(_file))
            {
                return Served(name, _epub);
            }

            return _entries.TryGetValue(name, out var content) ? Served(name, content) : NotFound(path);
        }

        private byte[] Index()
        {
            var fileName = Path.GetFileName(_file);
            var body = new StringBuilder();
            var title = fileName;
            if (PackagePath() is { } packagePath && _entries.TryGetValue(packagePath, out var packageBytes))
            {
                var package = XDocument.Load(new MemoryStream(packageBytes));
                title = package.Descendants(Dc + "title").FirstOrDefault()?.Value ?? fileName;
                var directory = packagePath[..(packagePath.LastIndexOf('/') + 1)];
                var hrefs = package.Descendants(Opf + "item")
                    .Where(item => item.Attribute("id") is not null && item.Attribute("href") is not null)
                    .ToDictionary(item => item.Attribute("id")!.Value, item => directory + Uri.UnescapeDataString(item.Attribute("href")!.Value), StringComparer.Ordinal);
                body.Append("<h2>Reading order</h2>\n<ol>\n");
                foreach (var idref in package.Descendants(Opf + "itemref").Select(itemref => itemref.Attribute("idref")?.Value))
                {
                    if (idref is not null && hrefs.TryGetValue(idref, out var href))
                    {
                        body.Append(System.Globalization.CultureInfo.InvariantCulture, $"<li><a href=\"/{Link(href)}\">{WebUtility.HtmlEncode(TitleOf(href))}</a> <small>{WebUtility.HtmlEncode(href)}</small></li>\n");
                    }
                }

                body.Append("</ol>\n");
            }

            body.Append(System.Globalization.CultureInfo.InvariantCulture, $"<p><a href=\"/{Link(fileName)}\" download>{WebUtility.HtmlEncode(fileName)}</a> ({_epub.Length:N0} bytes)</p>\n");
            body.Append("<details><summary>Every file in the book</summary>\n<ul>\n");
            foreach (var name in _entries.Keys.Order(StringComparer.Ordinal))
            {
                body.Append(System.Globalization.CultureInfo.InvariantCulture, $"<li><a href=\"/{Link(name)}\">{WebUtility.HtmlEncode(name)}</a></li>\n");
            }

            body.Append("</ul>\n</details>");
            return Html(200, title, body.ToString()).Body;
        }

        private string? PackagePath()
            => _entries.TryGetValue("META-INF/container.xml", out var container)
                ? XDocument.Load(new MemoryStream(container)).Descendants(Container + "rootfile").FirstOrDefault()?.Attribute("full-path")?.Value
                : null;

        private string TitleOf(string name)
            => _entries.TryGetValue(name, out var content) && TitleElement().Match(Encoding.UTF8.GetString(content)) is { Success: true } match
                ? WebUtility.HtmlDecode(match.Groups[1].Value.Trim())
                : name;

        private static string Link(string name) => string.Join('/', name.Split('/').Select(Uri.EscapeDataString));

        [GeneratedRegex("<title[^>]*>(.*?)</title>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
        private static partial Regex TitleElement();
    }
}
