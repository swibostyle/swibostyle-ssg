using SwiboStyle.Ssg.Lint;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Tests;

public sealed class AccessibilityRulesTests
{
    private static readonly MarkdownOptions Notation = MarkdownOptions.Default with { Ruby = true, DoubleBracketEmphasis = true };

    private static string[] Check(string text)
        => [.. new SourceLinter().AddAccessibility().CheckText("chapter.md", text, Notation).Select(diagnostic => diagnostic.ToString())];

    [Fact]
    public void ReportsAnImageWithoutAlternativeTextAndNamesTheStandards()
    {
        var found = Check("# Map\n\n![](map.png)\n\n![The town, seen from the north](town.png)\n");

        Assert.Equal(
            ["chapter.md(3,1): warning SSGA001: The image 'map.png' has no alternative text. Write what it shows between the brackets, or mark it as decoration with {role=presentation}. (WCAG 1.1.1; EPUB Accessibility 1.1; METI guidebook 2.4.1)"],
            found);
    }

    [Fact]
    public void PassesAnImageThatSaysItIsDecoration()
    {
        var found = Check("![](rule.png){role=presentation}\n\n![](mark.png){aria-hidden=true}\n\n<img src=\"rule.png\" alt=\"\">\n");

        Assert.Empty(found);
    }

    [Fact]
    public void TakesAWordWithARubyAsAlternativeText()
    {
        var found = Check("![地図《ちず》](map.png)\n\n![｜海《うみ》](sea.png)\n");

        Assert.Empty(found);
    }

    [Fact]
    public void ReportsAnImageElementWithoutTheAttribute()
    {
        var found = Check("Text <img src=\"face.png\"> here.\n\n<div>\n<img class=\"wide\" src='plan.png'>\n</div>\n");

        Assert.Equal(
            [
                "chapter.md(1,6): warning SSGA001: The image 'face.png' has no alt attribute. Write what it shows, or alt=\"\" if it is decoration. (WCAG 1.1.1; EPUB Accessibility 1.1; METI guidebook 2.4.1)",
                "chapter.md(3,1): warning SSGA001: The image 'plan.png' has no alt attribute. Write what it shows, or alt=\"\" if it is decoration. (WCAG 1.1.1; EPUB Accessibility 1.1; METI guidebook 2.4.1)",
            ],
            found);
    }

    [Fact]
    public void LeavesFindingsOfOtherRulesWithoutReferences()
    {
        var found = new SourceLinter().Add(new HeadingLevels()).CheckText("chapter.md", "# One\n\n### Three\n");

        Assert.Empty(Assert.Single(found).References);
        Assert.EndsWith("at a time.", Assert.Single(found).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReportsAWordWhoseCharactersEachCarryARuby()
    {
        var found = Check("これは漢《かん》字《じ》で、｜山《やま》｜田《だ》さんの東京《とうきょう》都《と》。\n\n漢字《かんじ》は読《よ》める。\n");

        Assert.Equal(
            [
                "chapter.md(1,4): warning SSGA002: '漢字' is written as 2 rubies in a row, which may be read aloud piece by piece. Write one ruby: ｜漢字《かんじ》. (METI guidebook 2.3.2)",
                "chapter.md(1,15): warning SSGA002: '山田' is written as 2 rubies in a row, which may be read aloud piece by piece. Write one ruby: ｜山田《やまだ》. (METI guidebook 2.3.2)",
            ],
            found);
    }

    [Fact]
    public void ReportsEmphasisMarksWrittenAsARuby()
    {
        var found = Check("ここが｜大事《・・》で、《《大事》》とも書ける。\n");

        Assert.Equal(
            ["chapter.md(1,4): warning SSGA003: The ruby on '大事' holds only emphasis marks, which are read aloud in place of the word or with it. Write the emphasis as emphasis and draw the marks in the stylesheet. (METI guidebook 2.3.3)"],
            found);
    }

    [Fact]
    public void ReportsOnceAFileWhoseRubiesNeverUseSmallKana()
    {
        var printed = Check("消化器《しようかき》と疾患《しつかん》と使用《しよう》。\n");
        var mixed = Check("消化器《しょうかき》と使用《しよう》。\n");
        var plain = Check("山《やま》と川《かわ》。\n");

        Assert.Equal(
            ["chapter.md(1,1): warning SSGA004: No ruby in the file uses small kana, and 'しようかき' and 2 more may need one (ゃ, ゅ, ょ or っ). Read aloud, full-size kana are read as they are written. (METI guidebook 2.3.1)"],
            printed);
        Assert.Empty(mixed);
        Assert.Empty(plain);
    }

    [Fact]
    public void ReportsAWordSpreadOutWithSpaces()
    {
        var found = Check("# 目\u3000次\n\nあ と が き。本文は 空白 を はさむ ことも ある。A か B。\n");

        Assert.Equal(
            [
                "chapter.md(1,3): warning SSGA005: '目\u3000次' spreads a word out with spaces, and may be read aloud one character at a time. Write '目次' and space it in the stylesheet. (WCAG 1.3.2; METI guidebook 2.2.4)",
                "chapter.md(3,1): warning SSGA005: 'あ と が き' spreads a word out with spaces, and may be read aloud one character at a time. Write 'あとがき' and space it in the stylesheet. (WCAG 1.3.2; METI guidebook 2.2.4)",
            ],
            found);
    }

    [Fact]
    public void ReportsALinkWhoseTextDoesNotSayWhereItLeads()
    {
        var found = Check("詳しくは[こちら](notes.md)。[※1](notes.md#n1) と [訳注の一覧](notes.md) は言わない。[Click here.](notes.md)\n");

        Assert.Equal(
            [
                "chapter.md(1,5): warning SSGA006: The link text 'こちら' does not say where the link leads. Put the link on words that name what it leads to. (WCAG 2.4.4; METI guidebook 2.2.5)",
                "chapter.md(1,65): warning SSGA006: The link text 'Click here.' does not say where the link leads. Put the link on words that name what it leads to. (WCAG 2.4.4; METI guidebook 2.2.5)",
            ],
            found);
    }
}
