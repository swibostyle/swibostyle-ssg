using Markdig.Syntax;
using SwiboStyle.Ssg.Epub;
using SwiboStyle.Ssg.Lint;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Tests;

public sealed class SourceLinterTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("swibo-lint-tests-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void ReportsWhatTheDefaultRulesFindWithFileLineAndColumn()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "guide", "image"));
        File.WriteAllText(Path.Combine(_directory, "guide", "image", "map.png"), "");
        File.WriteAllText(Path.Combine(_directory, "guide", "next page.md"), "# Next\n");
        File.WriteAllText(
            Path.Combine(_directory, "guide", "start.md"),
            "---\ntitle: Start\ndisplayorder: 10\ndescription: A start\n---\n# Start\n\n### Too deep\n\nSee [next](next%20page.md#top), [gone](gone.md) and ![a map](image/map.png).\n\n  ![no map](image/none.png) [out](../../elsewhere.md) [site](/about/) [dir](./image/)\n\n# Again\n");

        var found = SourceLinter.CreateDefault().CheckMarkdown(_directory);

        var start = _directory + "/guide/start.md";
        Assert.Equal(
            [
                $"{start}(3): warning SSG104: Nothing reads the front matter key 'displayorder'. Keys are told apart by case: write 'displayOrder'.",
                $"{start}(4): warning SSG104: Nothing reads the front matter key 'description'. Tell the rule about it if the project does.",
                $"{start}(8,1): warning SSG101: A level 3 heading follows a level 1 heading. Go one level deeper at a time.",
                $"{start}(10,33): error SSG103: 'gone.md' leads to 'guide/gone.md', and the content directory has no such file.",
                $"{start}(12,3): error SSG103: 'image/none.png' leads to 'guide/image/none.png', and the content directory has no such file.",
                $"{start}(14,1): warning SSG102: The file has more than one top-level heading. Keep one as the title of the page.",
            ],
            found.Select(diagnostic => diagnostic.ToString()));
        Assert.True(found.HasErrors());
    }

    [Fact]
    public void JudgesALinkAsAFileOnlyWhenItIsNotADirectoryOrAPage()
    {
        string[] files = ["start.md", "v1.0/notes.md", "appendix.md", "data/table.csv"];
        const string Text = "[a](./v1.0/) [b](v1.0) [c](appendix) [d](data/) [e](v2.0/) [f](missing) [g](data/table) [h](appendix.md#x)\n";

        var found = SourceLinter.CreateDefault().CheckText("start.md", Text, files: files);

        Assert.Equal(
            [
                "start.md(1,60): error SSG103: 'missing' leads to 'missing', and the content directory has no such file.",
                "start.md(1,73): error SSG103: 'data/table' leads to 'data/table', and the content directory has no such file.",
            ],
            found.Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void FindsNothingInAFileThatFollowsTheRules()
    {
        var found = SourceLinter.CreateDefault().CheckText(
            "chapter.md",
            "---\ntitle: A chapter\nroute: /chapter/\ndisplayOrder: 1\nexcludeIf: print\n---\n# A chapter\n\n## A section\n\n### A part\n\n## Another section\n\nBack to the [top](#a-chapter).\n");

        Assert.Empty(found);
        Assert.False(found.HasErrors());
    }

    [Fact]
    public void LeavesOutWhatTheSourceTurnsOff()
    {
        const string Text = """
            # Title

            <!-- lint-disable-next-line SSG101 -->
            ### Allowed

            #### Fine

            ## Back

            #### Reported

            <!-- lint-disable -->

            # Second title

            [gone](gone.md)

            <!-- lint-enable SSG103 -->

            # Third title

            [also gone](gone.md) <!-- lint-disable-next-line -->
            [quiet](gone.md)
            """;

        var found = SourceLinter.CreateDefault().CheckText("page.md", Text);

        Assert.Equal(["SSG101 10", "SSG103 22"], found.Select(diagnostic => $"{diagnostic.Id} {diagnostic.Line}"));
    }

    [Fact]
    public void LeavesOutTheRulesTheFrontMatterTurnsOffForTheFile()
    {
        var found = SourceLinter.CreateDefault().CheckText("page.md", "---\nlintDisable: [SSG101, SSG102]\n---\n# One\n\n### Deep\n\n# Two\n\n[gone](gone.md)\n");

        Assert.Equal(["SSG103"], found.Select(diagnostic => diagnostic.Id));
    }

    [Fact]
    public void ReportsFrontMatterThatCannotBeReadInsteadOfStopping()
    {
        var found = SourceLinter.CreateDefault().CheckText("page.md", "---\ntitle: One\n  nested: no\n---\nText\n");

        var only = Assert.Single(found);
        Assert.Equal("page.md(3): error SSG100: The front matter is not understood: nested keys and values that continue on the next line are not supported.", only.ToString());
    }

    [Fact]
    public void TakesTheSeverityAndTheKeysOfTheProject()
    {
        var linter = SourceLinter.CreateDefault()
            .Add(new FrontMatterKeys(["description", .. EpubSpineItem.FrontMatterKeys]), DiagnosticSeverity.Error)
            .Add(new HeadingLevels(), DiagnosticSeverity.Info)
            .Remove("SSG102");

        var found = linter.CheckText("page.md", "---\ndescription: Text\nepubType: bodymatter\ndate: 2026-01-01\n---\n# One\n\n### Deep\n\n# Two\n");

        Assert.Equal(
            [
                "page.md(4): error SSG104: Nothing reads the front matter key 'date'. Tell the rule about it if the project does.",
                "page.md(8,1): info SSG101: A level 3 heading follows a level 1 heading. Go one level deeper at a time.",
            ],
            found.Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void RunsARuleOfTheProjectOverTheTextTheSiteWouldRead()
    {
        var linter = new SourceLinter().Add(new LongParagraphs(limit: 20));

        var found = linter.CheckText("page.md", "---\ntitle: T\n---\nShort.\n\n｜漢字《かんじ》を読む長い長い段落がここに続いている。\n", new MarkdownOptions { Ruby = true });

        var only = Assert.Single(found);
        Assert.Equal("page.md(6,1): warning PROSE001: The paragraph has 27 characters; the limit is 20.", only.ToString());
    }

    [Fact]
    public void FindsMarkupABookCannotCarry()
    {
        const string Text = """
            # Chapter

            ![far](https://example.com/far.png) and ![near](image/near.png)

            A line with <button>a button</button> in it.

            <div>
              <img src = "https://example.com/other.png" alt="" />
              <script>let a = 1 < 2;</script>
              <!-- <script>an old example</script>
                   <iframe></iframe> -->
              <img alt="an http status diagram" src="image/near.png" /><video poster=//example.com/p.png></video>
            </div>

            Kept as a note: <!-- <form>old</form> --> and nothing else.

            ```html
            <script>not judged</script>
            ```
            """;

        var found = new SourceLinter().Add(new BookMarkup(), DiagnosticSeverity.Error).CheckText("chapter.md", Text);

        Assert.Equal(
            [
                "chapter.md(3,1): error SSG151: The image 'https://example.com/far.png' is fetched from another host. Put the file in the book.",
                "chapter.md(5,13): error SSG151: A book cannot carry <button>. Reading systems drop it, and stores may refuse the book.",
                "chapter.md(8,3): error SSG151: <img> points to another host. Put the file in the book.",
                "chapter.md(9,3): error SSG151: A book cannot carry <script>. Reading systems drop it, and stores may refuse the book.",
                "chapter.md(12,60): error SSG151: <video> points to another host. Put the file in the book.",
            ],
            found.Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void WritesEachFindingOnALineAndSaysWhetherAnyIsAnError()
    {
        SiteDiagnostic[] warnings = [new("X1", DiagnosticSeverity.Warning, "Careful.") { File = "a.md", Line = 2 }, new("X2", DiagnosticSeverity.Info, "By the way.")];
        var writer = new StringWriter { NewLine = "\n" };

        Assert.False(warnings.Write(writer));
        Assert.True(warnings.Append(new("X3", DiagnosticSeverity.Error, "Broken.") { File = "b.md" }).Write(writer));

        Assert.Equal("a.md(2): warning X1: Careful.\ninfo X2: By the way.\na.md(2): warning X1: Careful.\ninfo X2: By the way.\nb.md: error X3: Broken.\n", writer.ToString());
    }

    private sealed class LongParagraphs(int limit) : ISourceRule
    {
        public string Id => "PROSE001";

        public void Check(SourceDocument document, SourceReport report)
        {
            foreach (var paragraph in document.Syntax.Descendants<ParagraphBlock>())
            {
                var length = paragraph.Span.Length;
                if (length > limit)
                {
                    report.Add(paragraph, $"The paragraph has {length} characters; the limit is {limit}.");
                }
            }
        }
    }
}
