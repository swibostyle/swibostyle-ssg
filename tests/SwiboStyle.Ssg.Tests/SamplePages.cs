using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace SwiboStyle.Ssg.Tests
{
    /// <summary>A fictional service that page components, static paths and generated outputs all read.</summary>
    public sealed record NoteLibrary(IReadOnlyList<string> Slugs);
}

namespace SwiboStyle.Ssg.Tests.SamplePages
{
    [Route("/")]
    public sealed class Index : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "home こんにちは");
    }

    [Route("/404.html")]
    [SiteMetadata("sitemap", "false")]
    [SiteMetadata("title", "Not found")]
    public sealed class NotFound : ComponentBase;

    [Route("/api2-docs/")]
    public sealed class Api2Docs : ComponentBase;

    public sealed class Unrouted : ComponentBase;

    [Route("/never/")]
    public abstract class AbstractPage : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.SamplePages.Guide
{
    [Route("/guide/")]
    public sealed class Index : ComponentBase;

    [Route("/guide/getting-started")]
    public sealed class GettingStarted : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.SamplePages.Notes
{
    [Route("/notes/{slug}/")]
    public sealed class NotePage : ComponentBase, IStaticPaths
    {
        [Inject]
        public NoteLibrary Library { get; set; } = default!;

        [Parameter]
        public string Slug { get; set; } = "";

        public static IEnumerable<RouteValues> GetStaticPaths(IServiceProvider services)
            => services.GetRequiredService<NoteLibrary>().Slugs.Select(slug => new RouteValues { ["slug"] = slug });

        protected override void BuildRenderTree(RenderTreeBuilder builder)
            => builder.AddContent(0, $"{Slug} of {Library.Slugs.Count}");
    }
}

namespace SwiboStyle.Ssg.Tests.SamplePages.Archive
{
    [Route("/archive/{year}/")]
    [Route("/archive/by-year/{year}/")]
    [Route("/archive/all.html")]
    public sealed class ArchivePage : ComponentBase, IStaticPaths
    {
        [Parameter]
        public string? Year { get; set; }

        public static IEnumerable<RouteValues> GetStaticPaths(IServiceProvider services)
            => [new RouteValues { ["Year"] = "2001" }, new RouteValues { ["Year"] = "2002" }];
    }
}

namespace SwiboStyle.Ssg.Tests.SamplePages.Manual
{
    [Route("/manual/{*path}")]
    public sealed class ManualPage : ComponentBase, IStaticPaths
    {
        [Parameter]
        public string Path { get; set; } = "";

        public static IEnumerable<RouteValues> GetStaticPaths(IServiceProvider services)
            => [new RouteValues { ["path"] = "intro" }, new RouteValues { ["path"] = "setup/first-steps" }];

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Path);
    }
}

namespace SwiboStyle.Ssg.Tests.PrefixedPages
{
    [Route("/docs/")]
    public sealed class Index : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.OtherDirectoryPages.Guide
{
    [Route("/manual/")]
    public sealed class Index : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.ParameterDirectoryPages.Notes
{
    [Route("/{section}/")]
    public sealed class Index : ComponentBase, IStaticPaths
    {
        public static IEnumerable<RouteValues> GetStaticPaths(IServiceProvider services) => [];
    }
}

namespace SwiboStyle.Ssg.Tests.OtherNamePages
{
    [Route("/summary/")]
    public sealed class Overview : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.NamedIndexPages.Guide
{
    [Route("/guide/index/")]
    public sealed class Index : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.DeeperPages
{
    [Route("/overview/more/")]
    public sealed class Overview : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.SecondRoutePages
{
    [Route("/overview/")]
    [Route("/elsewhere/")]
    public sealed class Overview : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.NoStaticPathsPages
{
    [Route("/{id}/")]
    public sealed class Item : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.DuplicateMetadataPages
{
    [Route("/")]
    [SiteMetadata("title", "one")]
    [SiteMetadata("title", "two")]
    public sealed class Index : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.MarkdownRazorPages.Notes
{
    /// <summary>Named as Razor names the class of a file called <c>SideNote.md.razor</c>.</summary>
    [Route("/notes/side-note/")]
    public sealed class SideNote_md : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.TargetPages
{
    [Route("/always/")]
    public sealed class Always : ComponentBase;

    [Route("/epub-only/")]
    [IncludeIf("epub")]
    public sealed class EpubOnly : ComponentBase;

    [Route("/not-print/")]
    [ExcludeIf("print")]
    public sealed class NotPrint : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.PrintOnly
{
    /// <summary>A page that names its target for the components derived from it.</summary>
    [IncludeIf("print")]
    public abstract class PrintPage : ComponentBase
    {
    }
}

namespace SwiboStyle.Ssg.Tests.SharedRoutePages
{
    [Route("/colophon/")]
    [ExcludeIf("print")]
    public sealed class Colophon : ComponentBase
    {
        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
            => builder.AddContent(0, "for the e-book");
    }

    [Route("/colophon/")]
    public sealed class ColophonPrint : SwiboStyle.Ssg.Tests.PrintOnly.PrintPage
    {
        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
            => builder.AddContent(0, "for print");
    }
}

namespace SwiboStyle.Ssg.Tests.MisnamedPages
{
    [Route("/elsewhere/")]
    public sealed class Colophon : ComponentBase;
}

namespace SwiboStyle.Ssg.Tests.MisplacedTargetPages.Inner
{
    [Route("/colophon/")]
    [IncludeIf("print")]
    public sealed class ColophonPrint : ComponentBase;
}
