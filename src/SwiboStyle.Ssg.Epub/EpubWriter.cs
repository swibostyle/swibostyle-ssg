using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace SwiboStyle.Ssg.Epub;

/// <summary>Writes a site as an EPUB 3 book.</summary>
public static class EpubWriter
{
    private const string PackageDocument = "package.opf";
    private const string NavigationDocument = "nav.xhtml";
    private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly HashSet<string> ReservedPrefixes = new(StringComparer.Ordinal) { "a11y", "dcterms", "marc", "media", "onix", "rendition", "schema", "xsd" };

    private static readonly Dictionary<string, string> MediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xhtml"] = "application/xhtml+xml",
        [".css"] = "text/css",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".svg"] = "image/svg+xml",
        [".webp"] = "image/webp",
        [".otf"] = "font/otf",
        [".ttf"] = "font/ttf",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".js"] = "text/javascript",
        [".mp3"] = "audio/mpeg",
        [".m4a"] = "audio/mp4",
        [".mp4"] = "video/mp4",
    };

    /// <summary>
    /// Writes every output of <paramref name="site"/> into one EPUB file. Pages become XHTML content documents:
    /// a page served at <c>/chapter/</c> is the file <c>chapter.xhtml</c>, and references between outputs are rewritten to match.
    /// The package document and the navigation document are made from <paramref name="book"/>.
    /// </summary>
    /// <param name="site">The site whose outputs make the book.</param>
    /// <param name="epubFile">The file to write. An existing file is replaced.</param>
    /// <param name="book">The description of the book and its reading order.</param>
    /// <returns>The files in the book, in the order of the package.</returns>
    /// <exception cref="InvalidOperationException">
    /// A page is not well-formed XML, a reference leads to nothing in the book, a file has a type a book does not hold,
    /// the reading order names a page the site does not have, or the book has no page.
    /// </exception>
    public static async Task<IReadOnlyList<string>> WriteEpubAsync(this StaticSite site, string epubFile, EpubBook book)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentException.ThrowIfNullOrEmpty(epubFile);
        ArgumentNullException.ThrowIfNull(book);

        var staging = Directory.CreateTempSubdirectory("swibo-epub-");
        try
        {
            var written = await site.GenerateAsync(staging.FullName);
            var entries = Assemble(staging.FullName, written, book);
            var modified = (book.Modified ?? DateTimeOffset.UtcNow).ToUniversalTime();

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(epubFile))!);
            await using var stream = new FileStream(epubFile, FileMode.Create, FileAccess.ReadWrite);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name, name == "mimetype" ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                entry.LastWriteTime = modified;
                await using var target = entry.Open();
                await target.WriteAsync(content);
            }

            return entries.Select(entry => entry.Name).ToList();
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    private static List<(string Name, byte[] Content)> Assemble(string staging, IReadOnlyList<string> written, EpubBook book)
    {
        var bookFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in written)
        {
            var bookFile = EpubPaths.ForFile(file);
            if (bookFile is PackageDocument or NavigationDocument || bookFiles.ContainsValue(bookFile))
            {
                throw new InvalidOperationException($"More than one output of the site becomes '{bookFile}' in the book.");
            }

            bookFiles.Add(file, bookFile);
        }

        var textImages = book.TextImages is null ? null : new TextImageSet(book.TextImages, TextImageDirectory(book));
        var items = new List<Item>();
        foreach (var file in written)
        {
            var bookFile = bookFiles[file];
            if (!MediaTypes.TryGetValue(Path.GetExtension(bookFile), out var mediaType))
            {
                throw new InvalidOperationException($"{file}: a book does not hold files of this type. Leave it out of the site, or use a type a reading system knows.");
            }

            var source = Path.Combine(staging, file.Replace('/', Path.DirectorySeparatorChar));
            if (EpubPaths.IsPage(file))
            {
                var converted = XhtmlDocument.Convert(File.ReadAllText(source), file, bookFile, bookFiles.GetValueOrDefault, textImages);
                items.Add(new Item(bookFile, mediaType, converted.Content, [.. converted.Properties], IsPage: true));
            }
            else
            {
                var content = File.ReadAllBytes(source);
                if (book.Images is { } images && mediaType.StartsWith("image/", StringComparison.Ordinal))
                {
                    content = images.Process(new BookImageSource("/" + file, mediaType, content)) ?? content;
                }

                items.Add(new Item(bookFile, mediaType, content, [], IsPage: false));
            }
        }

        foreach (var (file, png) in textImages?.Files ?? [])
        {
            if (items.Exists(item => item.File == file))
            {
                throw new InvalidOperationException($"The image of a run of text would be '{file}', which the site already has.");
            }

            items.Add(new Item(file, MediaTypes[".png"], png, [], IsPage: false));
        }

        var spine = OrderPages(items, book, bookFiles);
        if (spine.Count == 0)
        {
            throw new InvalidOperationException("The book has no page.");
        }

        var cover = FindCover(items, book, bookFiles);
        cover?.Properties.Add("cover-image");
        var navigation = new Item(NavigationDocument, MediaTypes[".xhtml"], Navigation(book, spine), ["nav"], IsPage: false);
        var manifest = items.Append(navigation).ToList();
        for (var index = 0; index < manifest.Count; index++)
        {
            manifest[index].Id = $"item-{index + 1:D4}";
        }

        var root = book.ContentDirectory.Trim('/');
        var prefix = root.Length == 0 ? "" : root + "/";
        var entries = new List<(string, byte[])>
        {
            ("mimetype", Encoding.ASCII.GetBytes("application/epub+zip")),
            ("META-INF/container.xml", Xml(new XElement(
                Container + "container",
                new XAttribute("version", "1.0"),
                new XElement(
                    Container + "rootfiles",
                    new XElement(
                        Container + "rootfile",
                        new XAttribute("full-path", prefix + PackageDocument),
                        new XAttribute("media-type", "application/oebps-package+xml")))))),
            (prefix + PackageDocument, Xml(Package(book, manifest, spine, cover))),
        };
        entries.AddRange(manifest.Select(item => (prefix + item.File, item.Content)));
        return entries;
    }

    private static string TextImageDirectory(EpubBook book)
    {
        var directory = book.TextImageDirectory.Trim('/');
        return directory.Length == 0 ? "" : directory + "/";
    }

    private static List<(Item Item, EpubSpineItem? Listed)> OrderPages(List<Item> items, EpubBook book, Dictionary<string, string> bookFiles)
    {
        var pages = items.Where(item => item.IsPage).ToDictionary(item => item.File, StringComparer.Ordinal);
        var spine = new List<(Item, EpubSpineItem?)>();
        foreach (var listed in book.Spine)
        {
            var file = EpubPaths.FileForAddress(listed.Path);
            if (!bookFiles.TryGetValue(file, out var bookFile) || !pages.Remove(bookFile, out var page))
            {
                throw new InvalidOperationException($"The reading order names '{listed.Path}', which is not a page of the site, or is named twice.");
            }

            spine.Add((page, listed));
        }

        spine.AddRange(items.Where(item => pages.ContainsKey(item.File)).Select(item => (item, (EpubSpineItem?)null)));
        return spine;
    }

    private static Item? FindCover(List<Item> items, EpubBook book, Dictionary<string, string> bookFiles)
    {
        if (book.CoverImage is not { } path)
        {
            return null;
        }

        return bookFiles.TryGetValue(EpubPaths.FileForAddress(path), out var bookFile)
            && items.Find(item => item.File == bookFile) is { IsPage: false } cover
            && cover.MediaType.StartsWith("image/", StringComparison.Ordinal)
                ? cover
                : throw new InvalidOperationException($"The cover image '{path}' is not an image of the site.");
    }

    private static XElement Package(EpubBook book, List<Item> manifest, List<(Item Item, EpubSpineItem? Listed)> spine, Item? cover)
    {
        var modified = (book.Modified ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var metadata = new XElement(
            Opf + "metadata",
            new XAttribute(XNamespace.Xmlns + "dc", Dc.NamespaceName),
            new XElement(Dc + "identifier", new XAttribute("id", "book-id"), book.Identifier),
            Refined(new XElement(Dc + "title", book.Title), "title", FileAs(book.TitleFileAs)),
            new XElement(Dc + "language", book.Language),
            book.Authors.Select((creator, index) => Credit("creator", creator, index)),
            book.Contributors.Select((creator, index) => Credit("contributor", creator, index)),
            book.Publisher is null ? null : Refined(new XElement(Dc + "publisher", book.Publisher), "publisher", FileAs(book.PublisherFileAs)),
            book.Series is null ? null : Refined(
                new XElement(Opf + "meta", new XAttribute("property", "belongs-to-collection"), book.Series.Name),
                "series",
                ("collection-type", null, "series"),
                book.Series.Position is { } position ? ("group-position", null, position.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null,
                FileAs(book.Series.FileAs)),
            new XElement(Opf + "meta", new XAttribute("property", "dcterms:modified"), modified.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)),
            Rendition("layout", book.Rendition?.Layout, "reflowable", "pre-paginated"),
            Rendition("orientation", book.Rendition?.Orientation, "auto", "landscape", "portrait"),
            Rendition("spread", book.Rendition?.Spread, "auto", "none", "landscape", "both"),
            Accessibility(book.Accessibility, manifest),
            book.Meta.Where(meta => !meta.IsLegacy).Select(meta => new XElement(Opf + "meta", new XAttribute("property", Declared(meta.Name, book)), meta.Value)),
            cover is null ? null : new XElement(Opf + "meta", new XAttribute("name", "cover"), new XAttribute("content", cover.Id)),
            book.PrimaryWritingMode is null ? null : new XElement(Opf + "meta", new XAttribute("name", "primary-writing-mode"), new XAttribute("content", book.PrimaryWritingMode)),
            book.Meta.Where(meta => meta.IsLegacy).Select(meta => new XElement(Opf + "meta", new XAttribute("name", meta.Name), new XAttribute("content", meta.Value))));

        return new XElement(
            Opf + "package",
            new XAttribute("version", "3.0"),
            new XAttribute("unique-identifier", "book-id"),
            new XAttribute(XNamespace.Xml + "lang", book.Language),
            book.Prefixes.Count == 0 ? null : new XAttribute("prefix", string.Join(' ', book.Prefixes.Select(Prefix))),
            metadata,
            new XElement(
                Opf + "manifest",
                manifest.Select(item => new XElement(
                    Opf + "item",
                    new XAttribute("id", item.Id),
                    new XAttribute("href", item.File),
                    new XAttribute("media-type", item.MediaType),
                    item.Properties.Count == 0 ? null : new XAttribute("properties", string.Join(' ', item.Properties))))),
            new XElement(
                Opf + "spine",
                book.PageProgression switch
                {
                    EpubPageProgression.LeftToRight => new XAttribute("page-progression-direction", "ltr"),
                    EpubPageProgression.RightToLeft => new XAttribute("page-progression-direction", "rtl"),
                    _ => null,
                },
                spine.Select(entry => new XElement(
                    Opf + "itemref",
                    new XAttribute("idref", entry.Item.Id),
                    entry.Listed is { Linear: false } ? new XAttribute("linear", "no") : null,
                    entry.Listed?.Properties is { Length: > 0 } properties ? new XAttribute("properties", properties) : null))));
    }

    private static IEnumerable<XElement> Accessibility(EpubAccessibility? accessibility, List<Item> manifest)
    {
        if (accessibility is null)
        {
            yield break;
        }

        var modes = accessibility.AccessModes.Count > 0
            ? accessibility.AccessModes
            : manifest.Exists(item => item.MediaType.StartsWith("image/", StringComparison.Ordinal)) ? ["textual", "visual"] : ["textual"];
        var features = accessibility.Features.Append("tableOfContents").Distinct(StringComparer.Ordinal).ToList();
        if (features.Count > 1 && (features.Contains("none") || features.Contains("unknown")))
        {
            throw new InvalidOperationException("The accessibility features of the book say 'none' or 'unknown' together with a feature. A book is written with a table of contents, so leave those two out.");
        }

        var hazards = accessibility.Hazards.Count > 0 ? accessibility.Hazards : ["unknown"];
        if (hazards.Count > 1 && (hazards.Contains("none") || hazards.Contains("unknown")))
        {
            throw new InvalidOperationException("The accessibility hazards of the book say 'none' or 'unknown' together with another value. Either stands alone.");
        }

        if (accessibility.ConformsTo is not null && string.IsNullOrWhiteSpace(accessibility.CertifiedBy))
        {
            throw new InvalidOperationException($"The book claims to meet '{accessibility.ConformsTo}' and does not say who judged so. Set CertifiedBy, usually to the publisher.");
        }

        foreach (var mode in modes)
        {
            yield return Statement("schema:accessMode", Term(mode, "access mode"));
        }

        foreach (var sufficient in accessibility.AccessModesSufficient)
        {
            yield return sufficient.Count > 0
                ? Statement("schema:accessModeSufficient", string.Join(',', sufficient.Select(mode => Term(mode, "access mode"))))
                : throw new InvalidOperationException("A set of access modes that is enough to read the book names no access mode.");
        }

        foreach (var feature in features)
        {
            yield return Statement("schema:accessibilityFeature", Term(feature, "accessibility feature"));
        }

        foreach (var hazard in hazards)
        {
            yield return Statement("schema:accessibilityHazard", Term(hazard, "accessibility hazard"));
        }

        if (accessibility.Summary is { Length: > 0 } summary)
        {
            yield return Statement("schema:accessibilitySummary", summary);
        }

        if (accessibility.ConformsTo is { } conformsTo)
        {
            yield return new XElement(Opf + "meta", new XAttribute("property", "dcterms:conformsTo"), new XAttribute("id", "conformance"), conformsTo);
            yield return new XElement(Opf + "meta", new XAttribute("property", "a11y:certifiedBy"), new XAttribute("refines", "#conformance"), accessibility.CertifiedBy);
        }

        static XElement Statement(string property, string value) => new(Opf + "meta", new XAttribute("property", property), value);

        static string Term(string value, string kind)
            => IsName(value) ? value : throw new InvalidOperationException($"'{value}' is not an {kind}: a word of the Schema.org accessibility vocabulary, such as 'textual'.");
    }

    private static XElement? Rendition(string property, string? value, params string[] allowed)
        => value is null
            ? null
            : allowed.Contains(value, StringComparer.Ordinal)
                ? new XElement(Opf + "meta", new XAttribute("property", "rendition:" + property), value)
                : throw new InvalidOperationException($"'{value}' is not a value of rendition:{property}. It is one of: {string.Join(", ", allowed)}.");

    private static string Prefix(KeyValuePair<string, string> prefix)
        => IsName(prefix.Key) && prefix.Value.Length > 0 && !prefix.Value.Any(char.IsWhiteSpace)
            ? $"{prefix.Key}: {prefix.Value}"
            : throw new InvalidOperationException($"'{prefix.Key}: {prefix.Value}' is not a prefix and the address it stands for.");

    private static string Declared(string property, EpubBook book)
    {
        var colon = property.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            return IsName(property) ? property : throw new InvalidOperationException($"'{property}' is not the name of a property.");
        }

        var prefix = property[..colon];
        return IsName(prefix) && IsName(property[(colon + 1)..]) && (ReservedPrefixes.Contains(prefix) || book.Prefixes.ContainsKey(prefix))
            ? property
            : throw new InvalidOperationException($"The property '{property}' uses the prefix '{prefix}', which is not in the Prefixes of the book.");
    }

    private static bool IsName(string value)
        => value.Length > 0 && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

    private static IEnumerable<XElement> Credit(string element, EpubCreator creator, int index)
    {
        if (creator.Role is { } role && !(role.Length == 3 && role.All(char.IsAsciiLetterLower)))
        {
            throw new InvalidOperationException($"The role '{role}' of '{creator.Name}' is not a MARC relator code: three lower-case letters, such as 'aut' or 'ill'.");
        }

        return Refined(
            new XElement(Dc + element, creator.Name),
            $"{element}-{index + 1}",
            creator.Role is null ? null : ("role", "marc:relators", creator.Role),
            FileAs(creator.FileAs));
    }

    private static (string Property, string? Scheme, string Value)? FileAs(string? value)
        => string.IsNullOrEmpty(value) ? null : ("file-as", null, value);

    /// <summary>
    /// An element of the metadata, followed by the statements that say more about it. The element gets an identifier
    /// only when something refers to it.
    /// </summary>
    private static IEnumerable<XElement> Refined(XElement element, string id, params (string Property, string? Scheme, string Value)?[] statements)
    {
        var said = statements.OfType<(string Property, string? Scheme, string Value)>().ToList();
        if (said.Count > 0)
        {
            element.SetAttributeValue("id", id);
        }

        return said
            .Select(statement => new XElement(
                Opf + "meta",
                new XAttribute("refines", "#" + id),
                new XAttribute("property", statement.Property),
                statement.Scheme is null ? null : new XAttribute("scheme", statement.Scheme),
                statement.Value))
            .Prepend(element);
    }

    private static byte[] Navigation(EpubBook book, List<(Item Item, EpubSpineItem? Listed)> spine)
    {
        var xhtml = XhtmlDocument.Xhtml;
        var type = XhtmlDocument.Ops + "type";
        var listed = spine.Where(entry => entry.Listed is not null).Select(entry => (entry.Item, Listed: entry.Listed!)).ToList();
        var contents = listed.Where(entry => entry.Listed.InNavigation).ToList();
        if (contents.Count == 0)
        {
            contents = listed.Count > 0 ? listed : [(spine[0].Item, new EpubSpineItem("/", book.Title))];
        }

        var landmarks = listed.Where(entry => entry.Listed.Landmark is { Length: > 0 }).ToList();
        var document = new XElement(
            xhtml + "html",
            new XAttribute(XNamespace.Xmlns + "epub", XhtmlDocument.Ops.NamespaceName),
            new XAttribute("lang", book.Language),
            new XAttribute(XNamespace.Xml + "lang", book.Language),
            new XElement(
                xhtml + "head",
                new XElement(xhtml + "meta", new XAttribute("charset", "UTF-8")),
                new XElement(xhtml + "title", book.ContentsTitle)),
            new XElement(
                xhtml + "body",
                new XElement(
                    xhtml + "nav",
                    new XAttribute(type, "toc"),
                    new XAttribute("role", "doc-toc"),
                    new XAttribute("id", "toc"),
                    new XElement(xhtml + "h1", book.ContentsTitle),
                    new XElement(
                        xhtml + "ol",
                        contents.Select(entry => new XElement(
                            xhtml + "li",
                            new XElement(xhtml + "a", new XAttribute("href", entry.Item.File), entry.Listed.Title))))),
                landmarks.Count == 0
                    ? null
                    : new XElement(
                        xhtml + "nav",
                        new XAttribute(type, "landmarks"),
                        new XAttribute("id", "landmarks"),
                        new XAttribute("hidden", "hidden"),
                        new XElement(
                            xhtml + "ol",
                            landmarks.Select(entry => new XElement(
                                xhtml + "li",
                                new XElement(
                                    xhtml + "a",
                                    new XAttribute(type, entry.Listed.Landmark!),
                                    new XAttribute("href", entry.Item.File),
                                    entry.Listed.Title)))))));

        return Utf8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE html>\n" + document.ToString(SaveOptions.DisableFormatting) + "\n");
    }

    private static byte[] Xml(XElement root)
        => Utf8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + root + "\n");

    private sealed record Item(string File, string MediaType, byte[] Content, List<string> Properties, bool IsPage)
    {
        public string Id { get; set; } = "";
    }
}
