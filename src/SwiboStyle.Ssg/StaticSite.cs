using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.AspNetCore.Components;

namespace SwiboStyle.Ssg;

/// <summary>
/// A site defined by mapping pages, generated outputs and files to paths, and then written to a directory.
/// </summary>
/// <remarks>
/// Mapping only records what the site has. Components are collected, static paths are listed and directories are read
/// when the site is generated.
/// </remarks>
public sealed class StaticSite : IAsyncDisposable
{
    private const string IndexClassName = "Index";

    /// <summary>What Razor adds to the class name of a component written in a <c>.md.razor</c> file. It is not part of the route.</summary>
    private const string MarkdownSuffix = "_md";
    private const string ScanningMessage = "Collects page components by scanning the types of an assembly, which trimming may have removed.";

    private readonly PageRenderer _renderer;
    private readonly List<Func<IEnumerable<Output>>> _mappings = [];

    internal StaticSite(PageRenderer renderer) => _renderer = renderer;

    /// <summary>The name of what is being built, as set on the builder (<see cref="StaticSiteBuilder.Target"/>).</summary>
    public string? Target { get; init; }

    /// <summary>
    /// Whether something that names the targets it belongs to is part of this site.
    /// It is when <paramref name="includeIf"/> is empty or has <see cref="Target"/>, and <paramref name="excludeIf"/> does not have it.
    /// Names are compared without regard to case.
    /// </summary>
    public bool IsForTarget(IReadOnlyCollection<string> includeIf, IReadOnlyCollection<string> excludeIf)
    {
        ArgumentNullException.ThrowIfNull(includeIf);
        ArgumentNullException.ThrowIfNull(excludeIf);
        bool Has(IReadOnlyCollection<string> names) => Target is not null && names.Contains(Target, StringComparer.OrdinalIgnoreCase);
        return (includeIf.Count == 0 || Has(includeIf)) && !Has(excludeIf);
    }

    /// <summary>Creates a builder, on which the services of the site are registered.</summary>
    public static StaticSiteBuilder CreateBuilder() => new();

    /// <summary>
    /// Maps every component with a <c>@page</c> directive in a directory of the project, and below it, as pages.
    /// </summary>
    /// <param name="pathPrefix">The directory-style path that the directory is mapped to, such as <c>/</c>.</param>
    /// <param name="directory">The directory relative to the project, such as <c>Pages/</c>. It is read as a namespace below the root namespace.</param>
    /// <param name="assembly">The assembly that has the components. The entry assembly when omitted.</param>
    /// <param name="rootNamespace">The root namespace of the project. The name of the assembly when omitted.</param>
    /// <remarks>
    /// <para>
    /// The location of a component has to agree with each of its routes. The directories, in kebab case, are the first
    /// segments of the route, and none of them is a parameter. A route without parameters then ends with the class name
    /// in kebab case, or with nothing when the class is named <c>Index</c>. The <c>.md</c> of a <c>.md.razor</c> file
    /// is not part of the name. A route with a parameter, or one that ends
    /// in a file name such as <c>/404.html</c>, is free in the rest.
    /// </para>
    /// <para>
    /// A component whose route has parameters implements <see cref="IStaticPaths"/>. Each set of values makes one page.
    /// </para>
    /// <para>
    /// A component with <see cref="IncludeIfAttribute"/> or <see cref="ExcludeIfAttribute"/> is mapped only when it is for the
    /// <see cref="Target"/> of the site. Such a component is free in the last part of its route as well, so that two components,
    /// each for other targets, can be the same page: <c>Colophon.razor</c> and <c>ColophonPrint.razor</c> both at <c>/colophon/</c>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path prefix is not a directory-style site path.</exception>
    /// <exception cref="InvalidOperationException">No assembly is given and the process has no entry assembly.</exception>
    [RequiresUnreferencedCode(ScanningMessage)]
    public StaticSite MapPages(string pathPrefix, string directory, Assembly? assembly = null, string? rootNamespace = null)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var prefixSegments = Segments(DirectoryPath(pathPrefix).Value);
        assembly ??= Assembly.GetEntryAssembly()
            ?? throw new InvalidOperationException("The process has no entry assembly; pass the assembly that has the pages.");
        rootNamespace ??= assembly.GetName().Name ?? "";
        var pagesNamespace = string.Join('.', [rootNamespace, .. directory.Split('/', '\\', StringSplitOptions.RemoveEmptyEntries)]);

        _mappings.Add(() =>
        {
            var outputs = new List<Output>();
            foreach (var component in ComponentsIn(assembly, pagesNamespace))
            {
                if (!IsForTarget(
                    component.GetCustomAttribute<IncludeIfAttribute>()?.Targets ?? [],
                    component.GetCustomAttribute<ExcludeIfAttribute>()?.Targets ?? []))
                {
                    continue;
                }

                var templates = RoutePattern.DeclaredBy(component);
                string[] directories = [.. prefixSegments, .. Segments(component.Namespace![pagesNamespace.Length..], '.').Select(ToKebabCase)];
                var namesTargets = component.IsDefined(typeof(IncludeIfAttribute), inherit: true) || component.IsDefined(typeof(ExcludeIfAttribute), inherit: true);
                foreach (var template in templates)
                {
                    CheckLocation(component, template, directories, nameIsFree: namesTargets);
                }

                outputs.AddRange(PagesOf(component, templates, values: null));
            }

            return outputs;
        });
        return this;
    }

    /// <summary>
    /// Maps the pages of one component, at the paths its <c>@page</c> directives declare.
    /// </summary>
    /// <param name="values">
    /// The values of the route parameters, one set for each page. They are also passed to the component as parameters.
    /// When omitted, the component lists them by implementing <see cref="IStaticPaths"/>.
    /// </param>
    /// <exception cref="ArgumentException">The component has no <c>@page</c> directive.</exception>
    public StaticSite MapPage<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TComponent>(
        IEnumerable<RouteValues>? values = null)
        where TComponent : IComponent
    {
        var templates = RoutePattern.DeclaredBy(typeof(TComponent));
        _mappings.Add(() => PagesOf(typeof(TComponent), templates, values));
        return this;
    }

    /// <summary>Maps a page that is already built, at its own path.</summary>
    public StaticSite MapPage(Page page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _mappings.Add(() => [PageOutput(page)]);
        return this;
    }

    /// <summary>Maps a page whose document is made by a function instead of by rendering the page's component directly.</summary>
    internal StaticSite MapPage(Page page, Func<PageRenderer, Task<string>> render)
    {
        var output = new Output(SiteRoute.ForPage(page), Handler: async _ => SiteContent.FromText(await render(_renderer)));
        _mappings.Add(() => [output]);
        return this;
    }

    /// <summary>The name of a page in its path, from the name of its class or file.</summary>
    internal static string PageName(string name) => ToKebabCase(name);

    /// <summary>Maps a generated output: a function that makes the content served at a path.</summary>
    /// <param name="path">The path, such as <c>/sitemap.xml</c>.</param>
    /// <param name="handler">
    /// Makes the content, as text or bytes, once every route of the site is known.
    /// Nothing is written when it returns <see langword="null"/>.
    /// </param>
    /// <exception cref="ArgumentException">The path is not a valid site path.</exception>
    public StaticSite Map(string path, Func<SiteContext, SiteContent?> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Map(path, context => Task.FromResult(handler(context)));
    }

    /// <inheritdoc cref="Map(string, Func{SiteContext, SiteContent})"/>
    public StaticSite Map(string path, Func<SiteContext, Task<SiteContent?>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var output = new Output(new SiteRoute(SitePath.Parse(path), SiteRouteKind.Generated), Handler: handler);
        _mappings.Add(() => [output]);
        return this;
    }

    /// <summary>
    /// Maps every file under a directory, keeping its relative path.
    /// Files with a name that is never served (see <see cref="RefusedPaths"/>) are skipped.
    /// What comes back says more about the files: <c>site.MapFiles("/", "Pages").Exclude("**/*.md")</c>.
    /// Where two mappings copy one file to one place, the more specific decides, in whichever order they are written:
    /// one that names its files with <see cref="SiteFiles.Include"/> before one that takes a whole directory, then the
    /// one whose directory is further in. Two that are equally specific stop the build. So some files can be kept for
    /// one target, by <c>site.MapFiles("/fonts/", "Pages/fonts").IncludeIf("print")</c> or by
    /// <c>site.MapFiles("/", "Pages").Include("fonts/**").IncludeIf("print")</c>.
    /// </summary>
    /// <param name="pathPrefix">The directory-style path that the directory is mapped to, such as <c>/</c>.</param>
    /// <param name="sourceDirectory">The directory to copy from.</param>
    /// <param name="include">Decides, from the relative path with <c>/</c> separators, whether a file is copied. Every file is copied when omitted.</param>
    /// <exception cref="ArgumentException">The path prefix is not a directory-style site path.</exception>
    public SiteFiles MapFiles(string pathPrefix, string sourceDirectory, Func<string, bool>? include = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceDirectory);
        var prefix = DirectoryPath(pathPrefix).Value;
        var files = new SiteFiles();
        _mappings.Add(() => FilesIn(prefix, sourceDirectory, include, files));
        return files;
    }

    /// <summary>Writes every mapped output to its file under <paramref name="outputDirectory"/>. Nothing in the directory is deleted.</summary>
    /// <returns>The files written, relative to the output directory, in the order they were mapped.</returns>
    /// <exception cref="InvalidOperationException">
    /// Two routes are written to the same file, two equally specific mappings copy the same file, a component is not where its route says,
    /// or a route has parameters and nothing lists their values.
    /// </exception>
    /// <exception cref="DirectoryNotFoundException">A directory mapped with <see cref="MapFiles"/> does not exist.</exception>
    public async Task<IReadOnlyList<string>> GenerateAsync(string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(outputDirectory);

        var outputs = Decided(_mappings.SelectMany(mapping => mapping()));
        var kinds = new Dictionary<string, SiteRouteKind>(StringComparer.Ordinal);
        foreach (var route in outputs.Select(output => output.Route))
        {
            var relativeFile = route.Path.ToRelativeFile();
            if (!kinds.TryAdd(relativeFile, route.Kind))
            {
                throw new InvalidOperationException(
                    $"More than one route is written to '{relativeFile}': a {Describe(kinds[relativeFile])} and a {Describe(route.Kind)}.");
            }
        }

        var routes = outputs.Select(output => output.Route).ToList().AsReadOnly();
        var written = new List<string>();
        foreach (var output in outputs)
        {
            var relativeFile = output.Route.Path.ToRelativeFile();
            var file = Path.Combine(outputDirectory, relativeFile.Replace('/', Path.DirectorySeparatorChar));
            if (output.Page is not null)
            {
                await WriteAsync(file, SiteContent.FromText(await _renderer.RenderAsync(output.Page)));
            }
            else if (output.SourceFile is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.Copy(output.SourceFile, file, overwrite: true);
            }
            else if (await output.Handler!(new SiteContext(output.Route.Path, routes, _renderer.Services)) is { } content)
            {
                await WriteAsync(file, content);
            }
            else
            {
                continue;
            }

            written.Add(relativeFile);
        }

        return written;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _renderer.DisposeAsync();

    /// <summary>Converts a name in Pascal case to kebab case: <c>GettingStarted</c> to <c>getting-started</c>.</summary>
    private static string ToKebabCase(string name)
    {
        var kebab = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])))
            {
                kebab.Append('-');
            }

            kebab.Append(char.ToLowerInvariant(name[i]));
        }

        return kebab.ToString();
    }

    [RequiresUnreferencedCode(ScanningMessage)]
    private static IEnumerable<Type> ComponentsIn(Assembly assembly, string pagesNamespace)
        => assembly.GetTypes()
            .Where(type => !type.IsAbstract
                && typeof(IComponent).IsAssignableFrom(type)
                && type.IsDefined(typeof(RouteAttribute), inherit: false)
                && type.Namespace is { } typeNamespace
                && (typeNamespace == pagesNamespace || typeNamespace.StartsWith(pagesNamespace + ".", StringComparison.Ordinal)))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);

    private static void CheckLocation(Type component, string template, string[] directories, bool nameIsFree)
    {
        var segments = Segments(template);
        var inDirectories = segments.Take(directories.Length).ToArray();
        var directoryPath = "/" + string.Concat(directories.Select(directory => directory + "/"));
        if (!inDirectories.SequenceEqual(directories, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(inDirectories.Any(IsParameter)
                ? $"{component} has the route '{template}', but its location needs a route that starts with '{directoryPath}', without a parameter in that part."
                : $"{component} has the route '{template}', but its location needs a route that starts with '{directoryPath}'.");
        }

        if (nameIsFree || segments.Any(IsParameter) || Page.NamesFile(segments.LastOrDefault() ?? ""))
        {
            return;
        }

        var name = component.Name.EndsWith(MarkdownSuffix, StringComparison.Ordinal) ? component.Name[..^MarkdownSuffix.Length] : component.Name;
        var expected = name == IndexClassName ? directoryPath : directoryPath + ToKebabCase(name) + "/";
        if (RoutePattern.DirectoryForm(template) != expected)
        {
            throw new InvalidOperationException(
                $"{component} has the route '{template}', but its location needs the route '{expected}'.");
        }
    }

    private List<Output> PagesOf(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type component,
        IReadOnlyList<string> templates,
        IEnumerable<RouteValues>? values)
    {
        var outputs = new List<Output>();
        IReadOnlyList<RouteValues>? staticPaths = values?.ToList();
        foreach (var template in templates)
        {
            if (!Segments(template).Any(IsParameter))
            {
                outputs.Add(PageOutput(Page.FromTemplate(component, template, new Dictionary<string, object?>())));
                continue;
            }

            staticPaths ??= StaticPathsOf(component)
                ?? throw new InvalidOperationException(
                    $"{component} has the route '{template}' with parameters, so it has to implement {nameof(IStaticPaths)}, or be mapped with the values.");
            outputs.AddRange(staticPaths.Select(pathValues => PageOutput(Page.FromTemplate(component, template, pathValues))));
        }

        return outputs;
    }

    private List<RouteValues>? StaticPathsOf(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type component)
    {
        if (!typeof(IStaticPaths).IsAssignableFrom(component))
        {
            return null;
        }

        var method = component.GetInterfaceMap(typeof(IStaticPaths)).TargetMethods[0];
        var paths = (IEnumerable<RouteValues>)method.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [_renderer.Services], culture: null)!;
        return [.. paths];
    }

    /// <summary>
    /// Where more than one mapping copies one file to one place, the most specific decides, whichever was written
    /// first: one that names its files before one that takes a whole directory, then the one whose directory is
    /// deeper. Two that are equally specific stop the build. Then what is not for this target goes.
    /// </summary>
    private static List<Output> Decided(IEnumerable<Output> mapped)
    {
        var outputs = mapped.ToList();
        var deciding = new Dictionary<(string Path, string Source), Output>();
        foreach (var output in outputs.Where(output => output.SourceFile is not null))
        {
            var key = (output.Route.Path.Value, Path.GetFullPath(output.SourceFile!));
            if (!deciding.TryGetValue(key, out var other) || output.Specificity.CompareTo(other.Specificity) > 0)
            {
                deciding[key] = output;
            }
            else if (output.Specificity == other.Specificity)
            {
                throw new InvalidOperationException(
                    $"More than one mapping copies the file '{output.SourceFile}' to '{output.Route.Path.Value}', and none is more specific than the other, "
                    + "so it is not clear which decides about it. Narrow one of them (Include, Exclude), or map a directory further in.");
            }
        }

        return [.. outputs.Where(output =>
            !output.Withheld
            && (output.SourceFile is not { } source || ReferenceEquals(deciding[(output.Route.Path.Value, Path.GetFullPath(source))], output)))];
    }

    private List<Output> FilesIn(string prefix, string sourceDirectory, Func<string, bool>? include, SiteFiles files)
    {
        var withheld = !IsForTarget(files.IncludedFor, files.ExcludedFor);
        var specificity = (files.NamesFiles, Path.GetFullPath(sourceDirectory).TrimEnd(Path.DirectorySeparatorChar).Length);
        var outputs = new List<Output>();
        foreach (var source in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relativeFile = Path.GetRelativePath(sourceDirectory, source).Replace(Path.DirectorySeparatorChar, '/');
            if (!RefusedPaths.IsRefused(relativeFile) && (include is null || include(relativeFile)) && files.Has(relativeFile))
            {
                outputs.Add(new Output(new SiteRoute(SitePath.Parse(prefix + relativeFile), SiteRouteKind.File), SourceFile: source, Withheld: withheld, Specificity: specificity));
            }
        }

        outputs.Sort((left, right) => StringComparer.Ordinal.Compare(left.Route.Path.Value, right.Route.Path.Value));
        return outputs;
    }

    private static async Task WriteAsync(string file, SiteContent content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllBytesAsync(file, content.ToBytes());
    }

    private static Output PageOutput(Page page) => new(SiteRoute.ForPage(page), Page: page);

    private static SitePath DirectoryPath(string pathPrefix)
    {
        var path = SitePath.Parse(pathPrefix);
        return path.IsDirectory
            ? path
            : throw new ArgumentException($"A path prefix must end with '/': '{pathPrefix}'.", nameof(pathPrefix));
    }

    private static string[] Segments(string path, char separator = '/')
        => path.Split(separator, StringSplitOptions.RemoveEmptyEntries);

    private static bool IsParameter(string segment) => segment.Contains('{');

    private static string Describe(SiteRouteKind kind) => kind switch
    {
        SiteRouteKind.Page => "page",
        SiteRouteKind.Generated => "generated output",
        _ => "copied file",
    };

    private sealed record Output(
        SiteRoute Route,
        Page? Page = null,
        Func<SiteContext, Task<SiteContent?>>? Handler = null,
        string? SourceFile = null,
        bool Withheld = false,
        (bool Named, int Depth) Specificity = default);
}
