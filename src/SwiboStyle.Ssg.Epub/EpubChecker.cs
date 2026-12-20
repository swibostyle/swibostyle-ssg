using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Looks at a written <c>.epub</c> file for the mistakes that matter most: the layout of the archive, what the package
/// document has to say, files and manifest that do not match, and references inside the book that lead nowhere.
/// </summary>
/// <remarks>
/// It needs nothing but this library and takes milliseconds, so it can run in every build. It is not a replacement
/// for EPUBCheck, which checks the whole of the specification.
/// </remarks>
public static class EpubChecker
{
    /// <summary>The <c>mimetype</c> entry is not the first of the archive, is compressed, or has other content; or the archive cannot be read.</summary>
    public const string Mimetype = "SSG201";

    /// <summary><c>META-INF/container.xml</c> is missing, cannot be read, or names a package document that is not there.</summary>
    public const string Container = "SSG202";

    /// <summary>The package document lacks something it has to have.</summary>
    public const string Package = "SSG203";

    /// <summary>The reading order names something the manifest does not list.</summary>
    public const string Spine = "SSG204";

    /// <summary>The manifest lists a file the archive does not have, or lists one twice.</summary>
    public const string MissingFile = "SSG205";

    /// <summary>The archive has a file the manifest does not list.</summary>
    public const string UnlistedFile = "SSG206";

    /// <summary>A reference in a page leads to a file or to an identifier that is not there.</summary>
    public const string Reference = "SSG207";

    /// <summary>The properties of a manifest item do not match what the file contains.</summary>
    public const string Properties = "SSG208";

    /// <summary>A page is not well-formed XML.</summary>
    public const string Xml = "SSG209";

    private const string MediaType = "application/epub+zip";
    private const string XhtmlType = "application/xhtml+xml";

    private static readonly XNamespace ContainerNs = "urn:oasis:names:tc:opendocument:xmlns:container";
    private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace MathMl = "http://www.w3.org/1998/Math/MathML";
    private static readonly XNamespace Ops = "http://www.idpf.org/2007/ops";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    /// <summary>Checks an EPUB file.</summary>
    /// <param name="epubFile">The file.</param>
    /// <returns>What was found. Files inside the book are named as the file of the book, a slash, and the path inside it.</returns>
    public static IReadOnlyList<SiteDiagnostic> Check(string epubFile)
    {
        ArgumentException.ThrowIfNullOrEmpty(epubFile);
        var found = new List<SiteDiagnostic>();
        void Report(string id, DiagnosticSeverity severity, string message, string? entry = null, IXmlLineInfo? at = null)
            => found.Add(new(id, severity, message)
            {
                File = entry is null ? epubFile : $"{epubFile}/{entry}",
                Line = at is { } place && place.HasLineInfo() ? place.LineNumber : null,
                Column = at is { } position && position.HasLineInfo() ? position.LinePosition : null,
            });
        void Error(string id, string message, string? entry = null, IXmlLineInfo? at = null)
            => Report(id, DiagnosticSeverity.Error, message, entry, at);

        if (MimetypeProblem(epubFile) is { } problem)
        {
            Error(Mimetype, problem);
        }

        ZipArchive archive;
        try
        {
            archive = ZipFile.OpenRead(epubFile);
        }
        catch (InvalidDataException unreadable)
        {
            if (found.Count == 0)
            {
                Error(Mimetype, $"The archive cannot be read: {unreadable.Message}");
            }

            return found;
        }

        using (archive)
        {
            var entries = archive.Entries
                .Where(entry => !entry.FullName.EndsWith('/'))
                .GroupBy(entry => entry.FullName, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

            if (found.Count == 0 && entries.TryGetValue("mimetype", out var mimetype) && mimetype.Length != MediaType.Length)
            {
                Error(Mimetype, $"The content of 'mimetype' has to be exactly '{MediaType}', with nothing before or after it.");
            }

            if (PackageFile(entries, Error) is not { } packageFile || Load(entries[packageFile], packageFile, Package, Error) is not { Root: { } package })
            {
                return found;
            }

            var directory = packageFile[..(packageFile.LastIndexOf('/') + 1)];
            CheckMetadata(package, packageFile, Error);

            var items = new Dictionary<string, (string File, string MediaType, string[] Properties, XElement Element)>(StringComparer.Ordinal);
            var listed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in package.Element(Opf + "manifest")?.Elements(Opf + "item") ?? [])
            {
                var href = (string?)item.Attribute("href");
                if ((string?)item.Attribute("id") is not { Length: > 0 } id || string.IsNullOrEmpty(href) || (string?)item.Attribute("media-type") is not { Length: > 0 } mediaType)
                {
                    Error(Package, "A manifest item needs 'id', 'href' and 'media-type'.", packageFile, item);
                    continue;
                }

                if (IsRemote(href))
                {
                    continue;
                }

                var file = Resolve(directory, href);
                if (file is null || !entries.ContainsKey(file))
                {
                    Error(MissingFile, $"The manifest lists '{href}', and the book has no such file.", packageFile, item);
                    continue;
                }

                if (!listed.Add(file))
                {
                    Error(MissingFile, $"The manifest lists '{href}' more than once.", packageFile, item);
                    continue;
                }

                if (!items.TryAdd(id, (file, mediaType, Words((string?)item.Attribute("properties")), item)))
                {
                    Error(Package, $"Two manifest items have the id '{id}'.", packageFile, item);
                }
            }

            foreach (var name in entries.Keys.Order(StringComparer.Ordinal))
            {
                if (name != "mimetype" && name != packageFile && !name.StartsWith("META-INF/", StringComparison.Ordinal) && !listed.Contains(name))
                {
                    Report(UnlistedFile, DiagnosticSeverity.Warning, "The file is in the book, and the manifest does not list it.", name);
                }
            }

            var spine = package.Element(Opf + "spine");
            if (spine is null || !spine.Elements(Opf + "itemref").Any())
            {
                Error(Package, "The package document needs a spine with at least one itemref.", packageFile, spine ?? package);
            }

            foreach (var reference in spine?.Elements(Opf + "itemref") ?? [])
            {
                if ((string?)reference.Attribute("idref") is not { } idref || !items.ContainsKey(idref))
                {
                    Error(Spine, $"The spine names '{(string?)reference.Attribute("idref")}', and no manifest item has that id.", packageFile, reference);
                }
            }

            var navigation = items.Values.Count(item => item.Properties.Contains("nav"));
            if (navigation != 1)
            {
                Error(Properties, $"Exactly one manifest item has to carry the property 'nav'; {navigation.ToString(CultureInfo.InvariantCulture)} do.", packageFile, package.Element(Opf + "manifest") ?? package);
            }

            foreach (var item in items.Values.Where(item => item.Properties.Contains("nav") && item.MediaType != XhtmlType))
            {
                Error(Properties, $"The item that carries the property 'nav' has to be an XHTML page; this one is '{item.MediaType}'.", packageFile, item.Element);
            }

            var pages = new Dictionary<string, XDocument>(StringComparer.Ordinal);
            foreach (var item in items.Values.Where(item => item.MediaType == XhtmlType))
            {
                if (Load(entries[item.File], item.File, Xml, Error) is { } page)
                {
                    pages[item.File] = page;
                }
            }

            var identifiers = pages.ToDictionary(
                page => page.Key,
                page => page.Value.Descendants().Select(element => (string?)element.Attribute("id")).OfType<string>().ToHashSet(StringComparer.Ordinal),
                StringComparer.Ordinal);

            foreach (var item in items.Values.Where(item => pages.ContainsKey(item.File)))
            {
                var page = pages[item.File];
                CheckProperties(item.File, item.Properties, page, Error);
                foreach (var (attribute, url) in References(page))
                {
                    if (IsRemote(url) || url.Length == 0)
                    {
                        continue;
                    }

                    var hash = url.IndexOf('#', StringComparison.Ordinal);
                    var fragment = hash < 0 ? null : Uri.UnescapeDataString(url[(hash + 1)..]);
                    var path = hash < 0 ? url : url[..hash];
                    var question = path.IndexOf('?', StringComparison.Ordinal);
                    path = question < 0 ? path : path[..question];
                    var target = path.Length == 0 ? item.File : Resolve(item.File[..(item.File.LastIndexOf('/') + 1)], path);
                    if (target is null || !entries.ContainsKey(target))
                    {
                        Error(Reference, $"'{url}' leads to a file that is not in the book.", item.File, attribute);
                    }
                    else if (!string.IsNullOrEmpty(fragment) && identifiers.TryGetValue(target, out var known) && !known.Contains(fragment))
                    {
                        Error(Reference, $"'{url}' leads to the identifier '{fragment}', and '{target}' has no element with it.", item.File, attribute);
                    }
                }
            }
        }

        return found;
    }

    /// <summary>What is wrong with the first bytes of the file, which have to be the stored entry <c>mimetype</c>.</summary>
    private static string? MimetypeProblem(string epubFile)
    {
        var header = new byte[30 + 8 + MediaType.Length];
        int read;
        using (var stream = File.OpenRead(epubFile))
        {
            read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        }

        if (read < 30 || header[0] != 'P' || header[1] != 'K' || header[2] != 3 || header[3] != 4)
        {
            return "The file is not a ZIP archive.";
        }

        if (BitConverter.ToUInt16(header, 26) != 8 || Encoding.ASCII.GetString(header, 30, 8) != "mimetype")
        {
            return "The first entry of the archive has to be the file 'mimetype'.";
        }

        if (BitConverter.ToUInt16(header, 8) != 0)
        {
            return "The entry 'mimetype' has to be stored without compression.";
        }

        if (BitConverter.ToUInt16(header, 28) != 0)
        {
            return "The entry 'mimetype' must not have an extra field in its header.";
        }

        var sizeKnown = (BitConverter.ToUInt16(header, 6) & 0x08) == 0;
        return read < header.Length
            || Encoding.ASCII.GetString(header, 38, MediaType.Length) != MediaType
            || (sizeKnown && BitConverter.ToUInt32(header, 22) != MediaType.Length)
            ? $"The content of 'mimetype' has to be exactly '{MediaType}', with nothing before or after it."
            : null;
    }

    private static string? PackageFile(Dictionary<string, ZipArchiveEntry> entries, Action<string, string, string?, IXmlLineInfo?> error)
    {
        const string ContainerFile = "META-INF/container.xml";
        if (!entries.TryGetValue(ContainerFile, out var entry))
        {
            error(Container, $"The book has no '{ContainerFile}'.", null, null);
            return null;
        }

        if (Load(entry, ContainerFile, Container, error) is not { } container)
        {
            return null;
        }

        var rootfile = container.Root?.Element(ContainerNs + "rootfiles")?.Element(ContainerNs + "rootfile");
        if ((string?)rootfile?.Attribute("full-path") is not { Length: > 0 } path)
        {
            error(Container, "The container names no package document (rootfile with full-path).", ContainerFile, rootfile ?? container.Root);
            return null;
        }

        if (!entries.ContainsKey(path))
        {
            error(Container, $"The container names the package document '{path}', and the book has no such file.", ContainerFile, rootfile);
            return null;
        }

        return path;
    }

    private static void CheckMetadata(XElement package, string packageFile, Action<string, string, string?, IXmlLineInfo?> error)
    {
        var metadata = package.Element(Opf + "metadata");
        if (metadata is null)
        {
            error(Package, "The package document has no metadata.", packageFile, package);
            return;
        }

        foreach (var name in new[] { "identifier", "title", "language" })
        {
            if (!metadata.Elements(Dc + name).Any(element => element.Value.Trim().Length > 0))
            {
                error(Package, $"The metadata needs a dc:{name} with a value.", packageFile, metadata);
            }
        }

        var unique = (string?)package.Attribute("unique-identifier");
        if (string.IsNullOrEmpty(unique) || !metadata.Elements(Dc + "identifier").Any(element => (string?)element.Attribute("id") == unique))
        {
            error(Package, "The attribute 'unique-identifier' of the package has to name the id of a dc:identifier.", packageFile, package);
        }

        var modified = metadata.Elements(Opf + "meta").Where(meta => (string?)meta.Attribute("property") == "dcterms:modified" && meta.Attribute("refines") is null).ToList();
        if (modified.Count != 1
            || !DateTime.TryParseExact(modified[0].Value.Trim(), "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
        {
            error(Package, "The metadata needs exactly one dcterms:modified, in UTC and to the second, in the form YYYY-MM-DDThh:mm:ssZ.", packageFile, modified.Count > 0 ? modified[0] : metadata);
        }

        if (package.Element(Opf + "manifest") is null)
        {
            error(Package, "The package document has no manifest.", packageFile, package);
        }
    }

    private static void CheckProperties(string file, string[] declared, XDocument page, Action<string, string, string?, IXmlLineInfo?> error)
    {
        (string Property, XElement? Found, string What)[] expected =
        [
            ("svg", page.Descendants().FirstOrDefault(element => element.Name.Namespace == Svg), "SVG"),
            ("mathml", page.Descendants().FirstOrDefault(element => element.Name.Namespace == MathMl), "MathML"),
            ("scripted", page.Descendants().FirstOrDefault(element => element.Name == Xhtml + "script" || element.Name == Xhtml + "form"), "a script or a form"),
            ("nav", page.Descendants(Xhtml + "nav").FirstOrDefault(nav => Words((string?)nav.Attribute(Ops + "type")).Contains("toc")), "a table of contents (nav with epub:type=\"toc\")"),
        ];
        foreach (var (property, element, what) in expected)
        {
            if (element is not null && !declared.Contains(property) && property != "nav")
            {
                error(Properties, $"The page contains {what}, so its manifest item has to carry the property '{property}'.", file, element);
            }
            else if (element is null && declared.Contains(property) && property != "svg")
            {
                error(Properties, $"The manifest item carries the property '{property}', and the page does not contain {what}.", file, page.Root);
            }
        }
    }

    private static IEnumerable<(XAttribute Attribute, string Url)> References(XDocument page)
        => page.Descendants()
            .SelectMany(element => element.Attributes())
            .Where(attribute => attribute.Name == "href" || attribute.Name == "src" || attribute.Name == "poster" || attribute.Name == XLink + "href"
                || (attribute.Name == "data" && attribute.Parent?.Name == Xhtml + "object"))
            .Select(attribute => (attribute, attribute.Value.Trim()));

    private static XDocument? Load(ZipArchiveEntry entry, string name, string id, Action<string, string, string?, IXmlLineInfo?> error)
    {
        try
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException malformed)
        {
            error(id, $"The file is not well-formed XML: {malformed.Message}", name, new Place(malformed.LineNumber, malformed.LinePosition));
            return null;
        }
    }

    /// <summary>The path inside the book a relative URL leads to, or <see langword="null"/> when it leaves the book.</summary>
    private static string? Resolve(string directory, string url)
    {
        var segments = url.StartsWith('/') ? [] : new List<string>(directory.Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (var segment in Uri.UnescapeDataString(url).Split('/'))
        {
            switch (segment)
            {
                case "" or ".":
                    break;
                case "..":
                    if (segments.Count == 0)
                    {
                        return null;
                    }

                    segments.RemoveAt(segments.Count - 1);
                    break;
                default:
                    segments.Add(segment);
                    break;
            }
        }

        return string.Join('/', segments);
    }

    private static bool IsRemote(string url)
    {
        var colon = url.IndexOf(':', StringComparison.Ordinal);
        return url.StartsWith("//", StringComparison.Ordinal) || (colon > 0 && url.AsSpan(0, colon).IndexOfAny('/', '?', '#') < 0);
    }

    private sealed record Place(int LineNumber, int LinePosition) : IXmlLineInfo
    {
        public bool HasLineInfo() => LineNumber > 0;
    }

    private static string[] Words(string? value)
        => value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
}
