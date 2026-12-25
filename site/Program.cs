using SwiboStyle.Ssg;
using SwiboStyle.Ssg.Docs;
using SwiboStyle.Ssg.Docs.Components;
using SwiboStyle.Ssg.Docs.Pages;
using SwiboStyle.Ssg.Markdown;

var site = SsgApp.Create(args);
site.Data<SiteData>();

site.OnDemand
    .MapPage<OnDemand>(context => new Dictionary<string, object?> { ["RenderedAt"] = context.Request.Now })
    .MapPage<Form>()
    .MapHandler<FormHandler>();

if (SsgApp.IsBuild)
{
    site.Static.MapMarkdownPages<DocPage>(SiteData.ContentDirectory);

    site.Static.MapPage<NotFound>();
    site.Static.MapFiles("/", SiteData.ContentDirectory, file => !MarkdownTree.IsMarkdownFile(file));
    site.Static.MapFiles("/", "assets");
}

return await site.RunAsync();
