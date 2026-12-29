using SwiboStyle.Ssg.Lint;

namespace SwiboStyle.Ssg.Tests;

public sealed class AccessibilityRulesTests
{
    private static string[] Check(string text)
        => [.. new SourceLinter().AddAccessibility().CheckText("chapter.md", text).Select(diagnostic => diagnostic.ToString())];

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
}
