using System.Text.RegularExpressions;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SwiboStyle.Ssg.Markdown;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds an image without alternative text, which a screen reader or a reading system that reads aloud passes
/// over in silence. An image that is decoration says so: <c>![](rule.png){role=presentation}</c> in Markdown,
/// or <c>alt=""</c> on an <c>img</c> element written as HTML.
/// </summary>
public sealed partial class ImageAlternativeText : ISourceRule
{
    /// <inheritdoc />
    public string Id => "SSGA001";

    /// <inheritdoc />
    public IReadOnlyList<string> References { get; } = ["WCAG 1.1.1", "EPUB Accessibility 1.1", "METI guidebook 2.4.1"];

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var node in document.Syntax.Descendants())
        {
            switch (node)
            {
                case LinkInline { IsImage: true } image when !HasText(image) && !IsDecoration(image):
                    report.Add(image, $"The image '{image.Url}' has no alternative text. Write what it shows between the brackets, or mark it as decoration with {{role=presentation}}.");
                    break;
                case HtmlInline inline:
                    CheckHtml(inline, inline.Tag, report);
                    break;
                case HtmlBlock block:
                    CheckHtml(block, block.Lines.ToString(), report);
                    break;
            }
        }
    }

    private static void CheckHtml(MarkdownObject node, string html, SourceReport report)
    {
        foreach (Match tag in ImageTag().Matches(html))
        {
            if (!AltAttribute().IsMatch(tag.Value))
            {
                var source = SourceAttribute().Match(tag.Value) is { Success: true } match ? $" '{match.Groups[2].Value}'" : "";
                report.Add(node, $"The image{source} has no alt attribute. Write what it shows, or alt=\"\" if it is decoration.");
            }
        }
    }

    private static bool HasText(LinkInline image)
        => image.Descendants<LiteralInline>().Any(literal => !literal.Content.IsEmptyOrWhitespace())
            || image.Descendants<CodeInline>().Any()
            || image.Descendants<RubyInline>().Any(ruby => !string.IsNullOrWhiteSpace(ruby.BaseText));

    private static bool IsDecoration(LinkInline image)
        => image.TryGetAttributes()?.Properties is { } properties
            && properties.Exists(property =>
                (string.Equals(property.Key, "role", StringComparison.OrdinalIgnoreCase) && property.Value is "presentation" or "none")
                || (string.Equals(property.Key, "aria-hidden", StringComparison.OrdinalIgnoreCase) && property.Value is "true"));

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImageTag();

    [GeneratedRegex(@"\salt\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AltAttribute();

    [GeneratedRegex(@"\ssrc\s*=\s*([""'])(.*?)\1", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SourceAttribute();
}
