namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// What a book says about how it can be read: the discovery metadata of EPUB Accessibility, which stores and
/// libraries show to readers who look for books they can use. The values are those of the Schema.org
/// accessibility vocabulary, written as they are spelled there. Every statement is the publisher's claim; nothing
/// here checks that the book keeps it.
/// </summary>
public sealed record EpubAccessibility
{
    /// <summary>
    /// The senses the content is taken in through, such as <c>textual</c> and <c>visual</c>. When empty, the
    /// book says <c>textual</c>, and <c>visual</c> as well when it holds an image.
    /// </summary>
    public IReadOnlyList<string> AccessModes { get; init; } = [];

    /// <summary>
    /// The sets of senses that are each enough to read the whole book. A book whose images all have alternative
    /// text says <c>[["textual"]]</c>. Nothing is written when empty.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> AccessModesSufficient { get; init; } = [];

    /// <summary>
    /// What the book offers, such as <c>alternativeText</c>, <c>readingOrder</c>, <c>rubyAnnotations</c> or
    /// <c>displayTransformability</c>. <c>tableOfContents</c> is added, because every book is written with one.
    /// </summary>
    public IReadOnlyList<string> Features { get; init; } = [];

    /// <summary>
    /// What in the book can harm a reader, such as <c>flashing</c>, or <c>none</c> when nothing can. A book that
    /// does not say is written as <c>unknown</c>.
    /// </summary>
    public IReadOnlyList<string> Hazards { get; init; } = ["unknown"];

    /// <summary>A few sentences for a reader on how accessible the book is, in the language of the book.</summary>
    public string? Summary { get; init; }

    /// <summary>
    /// The standard the book is claimed to meet, such as <c>EPUB Accessibility 1.1 - WCAG 2.2 Level AA</c>.
    /// It needs <see cref="CertifiedBy"/>.
    /// </summary>
    public string? ConformsTo { get; init; }

    /// <summary>Who judged that the book meets <see cref="ConformsTo"/>: usually the publisher, named as an organization.</summary>
    public string? CertifiedBy { get; init; }
}
