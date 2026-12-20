using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.AspNetCore.Components;

namespace SwiboStyle.Ssg.Markdown;

/// <summary>
/// Makes pages of the Markdown files in a directory, such as the <c>Pages</c> directory of a site's project,
/// where they sit next to the pages written as components.
/// </summary>
public static class MarkdownPages
{
    /// <summary>The name of the parameter through which the layout receives the <see cref="MarkdownDocument"/>.</summary>
    public const string DocumentParameter = "Document";

    private const string ComponentExtension = ".md.razor";
    internal const string IncludeIfKey = "includeIf";
    internal const string ExcludeIfKey = "excludeIf";
    internal const string DisplayOrderKey = "displayOrder";

    /// <summary>
    /// Maps every Markdown file under <paramref name="directory"/> as a page, at the path its place in the directory gives it
    /// (see <see cref="MarkdownTree.SitePathFor(string)"/>), rendered by <typeparamref name="TLayout"/>.
    /// </summary>
    /// <typeparam name="TLayout">
    /// The component that draws the page around the document. It declares a parameter named <c>Document</c>
    /// of type <see cref="MarkdownDocument"/>, and decides from the document's metadata what else to show.
    /// </typeparam>
    /// <param name="site">The site to add the pages to.</param>
    /// <param name="directory">The directory to read. Other files in it are left alone.</param>
    /// <returns>
    /// The documents that were mapped, for a table of contents or a list. Those with <c>displayOrder</c> in their front matter
    /// come first, by its value; the rest follow in ordinal order of source path.
    /// </returns>
    /// <remarks>
    /// <c>route</c> in the front matter gives the path of the page, as <c>@page</c> does for a component
    /// (see <see cref="MarkdownTree.SitePathFor(string, MarkdownMetadata)"/>).
    /// A file whose front matter has <c>includeIf</c> or <c>excludeIf</c> (a name or a list of names) is mapped only when
    /// it is for the target of the site (<see cref="StaticSite.IsForTarget"/>). The same holds for the other overloads.
    /// </remarks>
    public static IReadOnlyList<MarkdownDocument> MapMarkdownPages<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TLayout>(
        this StaticSite site,
        string directory)
        where TLayout : IComponent
        => site.MapMarkdownPages<TLayout>(directory, MarkdownOptions.Default);

    /// <summary>
    /// Maps every Markdown file under <paramref name="directory"/> as a page, as the overload without options does,
    /// reading the notations that <paramref name="options"/> turns on.
    /// </summary>
    /// <typeparam name="TLayout">The component that draws the page around the document.</typeparam>
    /// <param name="site">The site to add the pages to.</param>
    /// <param name="directory">The directory to read. Other files in it are left alone.</param>
    /// <param name="options">The notations to read in addition to Markdown, such as ruby.</param>
    /// <returns>The documents that were mapped, in the order of the overload without options.</returns>
    public static IReadOnlyList<MarkdownDocument> MapMarkdownPages<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TLayout>(
        this StaticSite site,
        string directory,
        MarkdownOptions options)
        where TLayout : IComponent
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(options);

        var documents = InDisplayOrder(MarkdownTree.Load(directory, options).Where(document => IsForTarget(site, document.Metadata)));
        foreach (var document in documents)
        {
            site.MapPage(Page.Create<TLayout>(document.Path.Value, new Dictionary<string, object?> { [DocumentParameter] = document }));
        }

        return documents;
    }

    /// <summary>
    /// Maps every Markdown file under <paramref name="directory"/> as a page, and with them the <c>.md.razor</c> files
    /// of the project under the same directory: Markdown that uses components. Both are rendered by <typeparamref name="TLayout"/>.
    /// A <c>.md.razor</c> file is compiled into <paramref name="assembly"/>, so it is found there and not on disk.
    /// Its path ends with its file name in kebab case (<c>Pages/guide/SideNote.md.razor</c> is <c>/guide/side-note/</c>),
    /// unless its front matter has a <c>route</c>, and its title is the <c>title</c> of its front matter, or its file name.
    /// </summary>
    /// <typeparam name="TLayout">The component that draws the page around the document.</typeparam>
    /// <param name="site">The site to add the pages to.</param>
    /// <param name="directory">The directory to read, relative to the project.</param>
    /// <param name="options">The notations to read in addition to Markdown, such as ruby.</param>
    /// <param name="assembly">The assembly of the project, which has the components of the <c>.md.razor</c> files.</param>
    /// <returns>
    /// The documents that were mapped, in the order of the overload without options. The <see cref="MarkdownDocument.Html"/> of a
    /// <c>.md.razor</c> file is empty here; the layout receives the document with it filled in.
    /// </returns>
    [RequiresUnreferencedCode("Collects the components of .md.razor files by scanning the types of an assembly, which trimming may have removed.")]
    public static IReadOnlyList<MarkdownDocument> MapMarkdownPages<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TLayout>(
        this StaticSite site,
        string directory,
        MarkdownOptions options,
        Assembly assembly)
        where TLayout : IComponent
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var documents = new List<MarkdownDocument>(site.MapMarkdownPages<TLayout>(directory, options));

        var prefix = directory.Replace('\\', '/').Trim('/') is { Length: > 0 } trimmed && trimmed != "." ? trimmed + "/" : "";
        foreach (var component in assembly.GetTypes())
        {
            if (component.GetCustomAttribute<MarkdownSourceAttribute>() is not { } source
                || !source.SourceFile.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var relative = source.SourceFile[prefix.Length..];
            var lastSlash = relative.LastIndexOf('/');
            var name = relative[(lastSlash + 1)..^ComponentExtension.Length];
            var metadata = MarkdownMetadata.Split(source.SourceFile, source.FrontMatter).Metadata;
            var path = MarkdownTree.SitePathFor(
                relative,
                metadata,
                SitePath.Parse("/" + relative[..(lastSlash + 1)] + (name == "Index" ? "" : StaticSite.PageName(name) + "/"))).Value;
            if (!IsForTarget(site, metadata))
            {
                continue;
            }

            var document = new MarkdownDocument(relative, SitePath.Parse(path), metadata.GetString("title") is { Length: > 0 } title ? title : name, "")
            {
                Metadata = metadata,
            };

            documents.Add(document);
            site.MapPage(
                Page.Create<TLayout>(path, new Dictionary<string, object?> { [DocumentParameter] = document }),
                async renderer =>
                {
                    RenderFragment body = builder =>
                    {
                        builder.OpenComponent(0, component);
                        builder.CloseComponent();
                    };
                    var html = await renderer.RenderFragmentAsync(Page.Create<CascadingValue<MarkdownOptions>>(
                        path,
                        new Dictionary<string, object?> { ["Value"] = options, ["IsFixed"] = true, ["ChildContent"] = body }));
                    return await renderer.RenderAsync(Page.Create<TLayout>(
                        path,
                        new Dictionary<string, object?> { [DocumentParameter] = document with { Html = html } }));
                });
        }

        return InDisplayOrder(documents);
    }

    /// <summary>
    /// Documents with <c>displayOrder</c> in their front matter come first, by its value; the rest follow in ordinal order of source path.
    /// </summary>
    private static List<MarkdownDocument> InDisplayOrder(IEnumerable<MarkdownDocument> documents)
        => [.. documents
            .OrderBy(document => document.Metadata.GetInteger(DisplayOrderKey) is null)
            .ThenBy(document => document.Metadata.GetInteger(DisplayOrderKey))
            .ThenBy(document => document.SourceFile, StringComparer.Ordinal)];

    private static bool IsForTarget(StaticSite site, MarkdownMetadata metadata)
        => site.IsForTarget(metadata.GetList(IncludeIfKey), metadata.GetList(ExcludeIfKey));
}
