using System.Collections.Concurrent;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace SwiboStyle.Ssg.Markdown;

/// <summary>
/// Turns a directory of Markdown files into documents, using the layout that code hosting sites already render:
/// <c>README.md</c> is the page of its directory, and links between files are written as relative file paths.
/// </summary>
public static class MarkdownTree
{
    private const string MarkdownExtension = ".md";
    internal const string RouteKey = "route";
    internal const string OutputNameKey = "outputFileName";
    private static readonly string[] DirectoryIndexNames = ["README", "index"];

    private static readonly ConcurrentDictionary<MarkdownOptions, MarkdownPipeline> Pipelines = new();

    /// <summary>
    /// Loads every Markdown file under <paramref name="contentDirectory"/>, in ordinal order of source path.
    /// Files with a name that is never served (see <see cref="RefusedPaths"/>) are left out.
    /// </summary>
    public static IReadOnlyList<MarkdownDocument> Load(string contentDirectory)
        => Load(contentDirectory, MarkdownOptions.Default);

    /// <summary>
    /// Loads every Markdown file under <paramref name="contentDirectory"/>, in ordinal order of source path,
    /// reading the notations that <paramref name="options"/> turns on.
    /// Files with a name that is never served (see <see cref="RefusedPaths"/>) are left out.
    /// </summary>
    /// <remarks>
    /// A file whose front matter has <c>route</c> is served at that path instead of the one its place gives it
    /// (see <see cref="SitePathFor(string, MarkdownMetadata)"/>).
    /// Links between the files are still written as paths to the source files, and lead to the pages at their routes.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A <c>route</c> or an <c>outputFileName</c> is not what it has to be.</exception>
    public static IReadOnlyList<MarkdownDocument> Load(string contentDirectory, MarkdownOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentDirectory);
        ArgumentNullException.ThrowIfNull(options);

        var sourceFiles = Directory
            .EnumerateFiles(contentDirectory, "*", SearchOption.AllDirectories)
            .Where(IsMarkdownFile)
            .Select(file => System.IO.Path.GetRelativePath(contentDirectory, file).Replace(System.IO.Path.DirectorySeparatorChar, '/'))
            .Where(sourceFile => !RefusedPaths.IsRefused(sourceFile))
            .Order(StringComparer.Ordinal)
            .ToList();

        var texts = sourceFiles.ToDictionary(
            sourceFile => sourceFile,
            sourceFile => File.ReadAllText(System.IO.Path.Combine(contentDirectory, sourceFile)),
            StringComparer.Ordinal);
        var paths = sourceFiles.ToDictionary(
            sourceFile => sourceFile,
            sourceFile => SitePathFor(sourceFile, MarkdownMetadata.Split(sourceFile, texts[sourceFile]).Metadata),
            StringComparer.Ordinal);

        return sourceFiles
            .Select(sourceFile => Convert(sourceFile, texts[sourceFile], options, target => PathOf(paths, target)))
            .ToList();
    }

    /// <summary>
    /// The path of the page a link leads to. A link may write the name of the file percent-encoded
    /// (<c>my%20guide.md</c>), so the name is also looked up decoded.
    /// </summary>
    private static SitePath PathOf(Dictionary<string, SitePath> paths, string target)
        => paths.TryGetValue(target, out var path) || paths.TryGetValue(Uri.UnescapeDataString(target), out path)
            ? path
            : SitePathFor(target);

    /// <summary>Whether a file is treated as Markdown, judged by its extension without regard to case.</summary>
    public static bool IsMarkdownFile(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.EndsWith(MarkdownExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Converts one Markdown file.</summary>
    /// <param name="sourceFile">The file's path relative to the content directory, using <c>/</c> separators.</param>
    /// <param name="markdown">The file's text.</param>
    public static MarkdownDocument Convert(string sourceFile, string markdown)
        => Convert(sourceFile, markdown, MarkdownOptions.Default);

    /// <summary>Converts one Markdown file, reading the notations that <paramref name="options"/> turns on.</summary>
    /// <param name="sourceFile">The file's path relative to the content directory, using <c>/</c> separators.</param>
    /// <param name="markdown">The file's text.</param>
    /// <param name="options">The notations to read in addition to Markdown.</param>
    /// <remarks>
    /// The file's own <c>route</c> is honoured. Links to other Markdown files lead to the paths their file names give,
    /// since the other files are not read here; <see cref="Load(string, MarkdownOptions)"/> reads them all.
    /// </remarks>
    public static MarkdownDocument Convert(string sourceFile, string markdown, MarkdownOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceFile);
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(options);
        return Convert(sourceFile, markdown, options, SitePathFor);
    }

    private static MarkdownDocument Convert(string sourceFile, string markdown, MarkdownOptions options, Func<string, SitePath> pathOf)
    {

        var pipeline = Pipelines.GetOrAdd(options, CreatePipeline);
        var (metadata, body) = MarkdownMetadata.Split(sourceFile, markdown);
        var document = Parse(body, pipeline);
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (link.Url is { } url)
            {
                link.Url = RewriteLink(sourceFile, url, pathOf);
            }
        }

        var title = metadata.GetString("title") is { Length: > 0 } written
            ? written
            : document.Descendants<HeadingBlock>().FirstOrDefault(heading => heading.Level == 1) is { Inline: { } inline }
                ? PlainText(inline)
                : System.IO.Path.GetFileNameWithoutExtension(sourceFile);

        return new MarkdownDocument(sourceFile, SitePathFor(sourceFile, metadata), title, document.ToHtml(pipeline)) { Metadata = metadata };
    }

    /// <summary>
    /// Converts Markdown that is not a file of its own, such as the text inside a component. Links are left as written.
    /// </summary>
    internal static string ToHtml(string markdown, MarkdownOptions options)
    {
        var pipeline = Pipelines.GetOrAdd(options, CreatePipeline);
        return Parse(markdown, pipeline).ToHtml(pipeline);
    }

    /// <summary>The syntax tree of Markdown as the site reads it, for checks that look at the source.</summary>
    internal static Markdig.Syntax.MarkdownDocument ParseSyntax(string markdown, MarkdownOptions options)
        => Markdig.Markdown.Parse(markdown, Pipelines.GetOrAdd(options, CreatePipeline));

    private static Markdig.Syntax.MarkdownDocument Parse(string markdown, MarkdownPipeline pipeline)
    {
        var document = Markdig.Markdown.Parse(markdown, pipeline);
        foreach (var lineBreak in document.Descendants<LineBreakInline>().Where(JoinsUnspacedText).ToList())
        {
            lineBreak.Remove();
        }

        return document;
    }

    /// <summary>The path a Markdown file is served at.</summary>
    /// <param name="sourceFile">The file's path relative to the content directory, using <c>/</c> separators.</param>
    public static SitePath SitePathFor(string sourceFile)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceFile);

        var withoutExtension = sourceFile[..^MarkdownExtension.Length];
        var lastSlash = withoutExtension.LastIndexOf('/');
        var directory = lastSlash < 0 ? "" : withoutExtension[..(lastSlash + 1)];
        var name = withoutExtension[(lastSlash + 1)..];
        return DirectoryIndexNames.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? SitePath.Parse("/" + directory)
            : SitePath.Parse("/" + directory + name + "/");
    }

    /// <summary>
    /// The path a Markdown file is served at, which its front matter may set, as <c>@page</c> does for a component:
    /// <c>route: /guide/contents/</c>. Without it, the path comes from the place of the file.
    /// </summary>
    /// <param name="sourceFile">The file's path relative to the content directory, using <c>/</c> separators.</param>
    /// <param name="metadata">The front matter of the file.</param>
    /// <remarks>
    /// <c>outputFileName</c>, the key of an older tool, is read as well: it replaces only the file name, and the page stays
    /// in the directory of its file. A file has one or the other.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The <c>route</c> is not a path that starts and ends with <c>/</c>, the <c>outputFileName</c> is not one name,
    /// or the file has both.
    /// </exception>
    public static SitePath SitePathFor(string sourceFile, MarkdownMetadata metadata)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceFile);
        ArgumentNullException.ThrowIfNull(metadata);
        return SitePathFor(sourceFile, metadata, SitePathFor(sourceFile));
    }

    /// <summary>The path of a page from its front matter, or else <paramref name="byPlace"/>.</summary>
    internal static SitePath SitePathFor(string sourceFile, MarkdownMetadata metadata, SitePath byPlace)
    {
        var route = metadata.GetString(RouteKey);
        var name = metadata.GetString(OutputNameKey);
        if (route is not null && name is not null)
        {
            throw new InvalidOperationException($"{sourceFile}: the front matter has both '{RouteKey}' and '{OutputNameKey}'. Keep '{RouteKey}'.");
        }

        if (route is not null)
        {
            try
            {
                if (route.StartsWith('/') && route.EndsWith('/') && route.IndexOfAny(['?', '#', '{']) < 0 && SitePath.Parse(route) is { IsDirectory: true } path)
                {
                    return path;
                }
            }
            catch (ArgumentException)
            {
            }

            throw new InvalidOperationException($"{sourceFile}: '{RouteKey}: {route}' has to be a path that starts and ends with '/', such as '/guide/contents/'.");
        }

        if (name is null)
        {
            return byPlace;
        }

        return name.Length > 0 && name.IndexOfAny(['/', '\\', '?', '#']) < 0 && name is not ("." or "..")
            ? SitePath.Parse("/" + sourceFile[..(sourceFile.LastIndexOf('/') + 1)] + name + "/")
            : throw new InvalidOperationException(
                $"{sourceFile}: '{OutputNameKey}: {name}' has to be one name, without a directory. Use '{RouteKey}' to give the whole path.");
    }

    /// <summary>
    /// Rewrites a link found in <paramref name="sourceFile"/> so that it works from the page's site path.
    /// Relative links become absolute site paths, and links to Markdown files point to their pages.
    /// Links that leave the content directory, absolute links, and fragment-only links are returned unchanged.
    /// </summary>
    public static string RewriteLink(string sourceFile, string url)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceFile);
        ArgumentNullException.ThrowIfNull(url);
        return RewriteLink(sourceFile, url, SitePathFor);
    }

    private static string RewriteLink(string sourceFile, string url, Func<string, SitePath> pathOf)
    {
        if (SourceFileOf(sourceFile, url) is not { } target)
        {
            return url;
        }

        var suffixStart = url.IndexOfAny(['?', '#']);
        var suffix = suffixStart < 0 ? "" : url[suffixStart..];
        if (IsMarkdownFile(target))
        {
            return pathOf(target).Value + suffix;
        }

        var isDirectory = (suffixStart < 0 ? url : url[..suffixStart]).EndsWith('/') && target.Length > 0;
        return "/" + target + (isDirectory ? "/" : "") + suffix;
    }

    /// <summary>
    /// The file of the content directory a relative link in <paramref name="sourceFile"/> leads to, without its query
    /// and fragment, or <see langword="null"/> for a link that is absolute, only a fragment, or leaves the directory.
    /// </summary>
    internal static string? SourceFileOf(string sourceFile, string url)
    {
        if (url.Length == 0 || url[0] is '/' or '#' or '?' || HasScheme(url))
        {
            return null;
        }

        var suffixStart = url.IndexOfAny(['?', '#']);
        var relativeTarget = suffixStart < 0 ? url : url[..suffixStart];

        var segments = new List<string>(sourceFile.Split('/')[..^1]);
        foreach (var segment in relativeTarget.Split('/'))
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

    /// <summary>
    /// Whether a line break inside a paragraph sits between two characters of a script written without spaces
    /// between words, such as Japanese. Rendering such a break as a space would put a gap in the middle of a sentence.
    /// </summary>
    private static bool JoinsUnspacedText(LineBreakInline lineBreak)
        => !lineBreak.IsHard
            && lineBreak.PreviousSibling switch
            {
                LiteralInline { Content: { Length: > 0 } before } => IsUnspacedScript(before.Text[before.End]),
                RubyInline => true,
                _ => false,
            }
            && lineBreak.NextSibling switch
            {
                LiteralInline { Content: { Length: > 0 } after } => IsUnspacedScript(after.Text[after.Start]),
                RubyInline => true,
                _ => false,
            };

    private static MarkdownPipeline CreatePipeline(MarkdownOptions options)
    {
        var builder = new MarkdownPipelineBuilder()
            .UsePipeTables()
            .UseGenericAttributes()
            .UseAutoIdentifiers(AutoIdentifierOptions.GitHub);
        if (options.HardLineBreaks)
        {
            builder.UseSoftlineBreakAsHardlineBreak();
        }

        if (options.Ruby || options.DoubleBracketEmphasis)
        {
            builder.Extensions.AddIfNotAlready(new BracketNotation(options));
        }

        return builder.Build();
    }

    private static bool IsUnspacedScript(char character)
        => character is (>= '\u3000' and <= '\u30FF')
            or (>= '\u3400' and <= '\u9FFF')
            or (>= '\uF900' and <= '\uFAFF')
            or (>= '\uFF00' and <= '\uFFEF');

    private static bool HasScheme(string url)
    {
        var colon = url.IndexOf(':');
        return colon > 0 && url.AsSpan(0, colon).IndexOfAny('/', '?', '#') < 0;
    }

    private static string PlainText(ContainerInline inline)
        => string.Concat(inline.Descendants().Select(descendant => descendant switch
        {
            LiteralInline literal => literal.Content.ToString(),
            CodeInline code => code.Content,
            RubyInline ruby => ruby.BaseText,
            _ => "",
        }));
}
