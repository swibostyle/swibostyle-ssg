using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace SwiboStyle.Ssg.Lint;

/// <summary>
/// Finds a link whose text does not say where it leads, such as "here" or "こちら". A reader who moves from
/// link to link hears only the text. Marks of notes, such as <c>※1</c>, are not judged.
/// </summary>
public sealed class LinkText : ISourceRule
{
    private static readonly HashSet<string> Vague = new(StringComparer.OrdinalIgnoreCase)
    {
        "here", "click here", "click", "more", "read more", "link", "this", "this page",
        "こちら", "こちらへ", "こちらから", "こちらをクリック", "ここ", "ここから", "ここをクリック", "クリック", "リンク", "詳細", "詳しくは", "詳しくはこちら", "もっと見る", "続き", "続きを読む",
    };

    /// <inheritdoc />
    public string Id => "SSGA006";

    /// <inheritdoc />
    public IReadOnlyList<string> References { get; } = ["WCAG 2.4.4", "METI guidebook 2.2.5"];

    /// <inheritdoc />
    public void Check(SourceDocument document, SourceReport report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        foreach (var link in document.Syntax.Descendants<LinkInline>().Where(link => !link.IsImage))
        {
            var text = string.Concat(link.Descendants<LiteralInline>().Select(literal => literal.Content.ToString())).Trim();
            if (Vague.Contains(text.TrimEnd('。', '.', '！', '!', '→', '»', '＞', '>').Trim()))
            {
                report.Add(link, $"The link text '{text}' does not say where the link leads. Put the link on words that name what it leads to.");
            }
        }
    }
}
