using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Turns a page rendered for the web into a content document of a book. A book is read as XML, so the page has to be
/// well-formed apart from what the renderer always writes the HTML way (see <see cref="WellFormedTags"/>);
/// what it leaves implicit as HTML (the namespace) is added, and its references are pointed at files of the book.
/// </summary>
internal static class XhtmlDocument
{
    public static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";
    public static readonly XNamespace Ops = "http://www.idpf.org/2007/ops";
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace MathMl = "http://www.w3.org/1998/Math/MathML";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    private const string Entities =
        "<!ENTITY nbsp '&#160;'><!ENTITY copy '&#169;'><!ENTITY reg '&#174;'><!ENTITY trade '&#8482;'>"
        + "<!ENTITY hellip '&#8230;'><!ENTITY mdash '&#8212;'><!ENTITY ndash '&#8211;'><!ENTITY laquo '&#171;'><!ENTITY raquo '&#187;'>"
        + "<!ENTITY lsquo '&#8216;'><!ENTITY rsquo '&#8217;'><!ENTITY ldquo '&#8220;'><!ENTITY rdquo '&#8221;'>"
        + "<!ENTITY times '&#215;'><!ENTITY middot '&#183;'><!ENTITY yen '&#165;'><!ENTITY emsp '&#8195;'><!ENTITY ensp '&#8194;'>";

    private static readonly HashSet<string> VoidElements = new(StringComparer.Ordinal)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr",
    };

    private static readonly string[] ReferenceAttributes = ["href", "src", "poster"];

    /// <summary>The result of converting one page.</summary>
    /// <param name="Content">The document, encoded as UTF-8.</param>
    /// <param name="Properties">The manifest properties the document needs, such as <c>svg</c>.</param>
    public sealed record Converted(byte[] Content, IReadOnlyList<string> Properties);

    /// <summary>Converts a page.</summary>
    /// <param name="html">The page as the site rendered it.</param>
    /// <param name="file">The file the site wrote the page to, for messages and for resolving references.</param>
    /// <param name="bookFile">The file of the page in the book.</param>
    /// <param name="bookFileFor">Gives the file in the book of a file written by the site, or <see langword="null"/> when the site has no such file.</param>
    /// <param name="textImages">Replaces runs of text with images, or <see langword="null"/> to leave the text as it is.</param>
    public static Converted Convert(string html, string file, string bookFile, Func<string, string?> bookFileFor, TextImageSet? textImages = null)
    {
        var document = Parse(html, file);
        var root = document.Root!;
        if (root.Name.LocalName != "html")
        {
            throw new InvalidOperationException($"{file}: a page of a book has to be a whole document with an html element at its root, not '{root.Name.LocalName}'.");
        }

        Qualify(root, Xhtml);
        root.SetAttributeValue(XNamespace.Xmlns + "epub", Ops.NamespaceName);

        var address = EpubPaths.SiteAddress(file);
        foreach (var element in root.DescendantsAndSelf())
        {
            element.Attribute("markdown")?.Remove();
            foreach (var attribute in element.Attributes().Where(IsReference).ToList())
            {
                attribute.Value = Rewrite(attribute.Value, file, address, bookFile, bookFileFor);
            }

            if (element.Name.Namespace == Xhtml && element.IsEmpty && !VoidElements.Contains(element.Name.LocalName))
            {
                element.Value = "";
            }
        }

        foreach (var block in root.Descendants(Xhtml + "pre"))
        {
            EndWithoutALineBreak(block);
        }

        textImages?.Replace(root, imageFile => EpubPaths.Relative(bookFile, imageFile));

        var properties = new List<string>();
        AddWhen(properties, "mathml", root.Descendants().Any(element => element.Name.Namespace == MathMl));
        AddWhen(properties, "scripted", root.Descendants(Xhtml + "script").Any());
        AddWhen(properties, "svg", root.Descendants().Any(element => element.Name.Namespace == Svg));

        var text = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE html>\n");
        text.Append(root.ToString(SaveOptions.DisableFormatting)).Append('\n');
        return new Converted(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text.ToString()), properties);
    }

    /// <summary>Takes the line break off the end of preformatted text. A browser shows none there, but a layout in pages can count it as one more line.</summary>
    private static void EndWithoutALineBreak(XElement block)
    {
        if (block.DescendantNodes().LastOrDefault() is XText { Value: [.., '\n'] } last)
        {
            last.Value = last.Value[..^(last.Value.EndsWith("\r\n", StringComparison.Ordinal) ? 2 : 1)];
        }
    }

    private static XDocument Parse(string html, string file)
    {
        var body = html.TrimStart();
        if (body.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase))
        {
            body = body[(body.IndexOf('>') + 1)..];
        }

        var names = new NameTable();
        var namespaces = new XmlNamespaceManager(names);
        namespaces.AddNamespace("epub", Ops.NamespaceName);
        namespaces.AddNamespace("xlink", XLink.NamespaceName);
        var context = new XmlParserContext(names, namespaces, "html", null, null, Entities, "", "", XmlSpace.Preserve);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new StringReader(WellFormedTags.Close(body)), settings, context);
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException exception)
        {
            throw new InvalidOperationException(
                $"{file}: the page is not well-formed XML, which a book requires (close every element that has content, and quote every attribute value): {exception.Message}",
                exception);
        }
    }

    /// <summary>Puts the elements that name no namespace into the one HTML gives them.</summary>
    private static void Qualify(XElement element, XNamespace current)
    {
        if (element.Name.Namespace == XNamespace.None)
        {
            current = element.Name.LocalName switch
            {
                "svg" => Svg,
                "math" => MathMl,
                _ => current,
            };
            element.Name = current + element.Name.LocalName;
        }
        else
        {
            current = element.Name.Namespace;
        }

        var forChildren = element.Name == Svg + "foreignObject" ? Xhtml : current;
        foreach (var child in element.Elements())
        {
            Qualify(child, forChildren);
        }
    }

    private static bool IsReference(XAttribute attribute)
        => (attribute.Name.Namespace == XNamespace.None && ReferenceAttributes.Contains(attribute.Name.LocalName, StringComparer.Ordinal))
            || attribute.Name == XLink + "href";

    private static string Rewrite(string reference, string file, string address, string bookFile, Func<string, string?> bookFileFor)
    {
        if (reference.Length == 0 || reference[0] == '#' || reference.StartsWith("//", StringComparison.Ordinal) || HasScheme(reference))
        {
            return reference;
        }

        var suffixStart = reference.IndexOfAny(['?', '#']);
        var target = suffixStart < 0 ? reference : reference[..suffixStart];
        var fragment = reference.IndexOf('#') is >= 0 and var hash ? reference[hash..] : "";
        if (target.Length == 0)
        {
            return reference;
        }

        var resolved = EpubPaths.Resolve(address, Uri.UnescapeDataString(target));
        if (resolved is null || bookFileFor(EpubPaths.FileForAddress(resolved)) is not { } targetFile)
        {
            throw new InvalidOperationException($"{file}: the reference '{reference}' leads to nothing in the book.");
        }

        return EpubPaths.Relative(bookFile, targetFile) + fragment;
    }

    private static bool HasScheme(string reference)
    {
        var colon = reference.IndexOf(':');
        return colon > 0 && reference.AsSpan(0, colon).IndexOfAny('/', '?', '#') < 0;
    }

    private static void AddWhen(List<string> properties, string property, bool condition)
    {
        if (condition)
        {
            properties.Add(property);
        }
    }
}
