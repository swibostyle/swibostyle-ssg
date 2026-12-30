namespace SwiboStyle.Ssg.Epub;

/// <summary>What a book says about itself, and the order its pages are read in.</summary>
public sealed record EpubBook
{
    /// <summary>The title of the book.</summary>
    public required string Title { get; init; }

    /// <summary>
    /// The identifier that stays the same across editions of the book, such as <c>urn:uuid:...</c> or <c>urn:isbn:...</c>.
    /// Reading systems use it to tell one book from another.
    /// </summary>
    public required string Identifier { get; init; }

    /// <summary>The language of the book as a BCP 47 tag, such as <c>ja</c>.</summary>
    public required string Language { get; init; }

    /// <summary>The form of the title a catalogue sorts by, such as its reading when it is written in kanji.</summary>
    public string? TitleFileAs { get; init; }

    /// <summary>
    /// Those who made the book, in the order they are credited. A name alone is enough;
    /// an <see cref="EpubCreator"/> also says what they did and how the name is sorted.
    /// </summary>
    public IReadOnlyList<EpubCreator> Authors { get; init; } = [];

    /// <summary>Those who helped to make the book and are credited after its makers, such as the designer of the cover.</summary>
    public IReadOnlyList<EpubCreator> Contributors { get; init; } = [];

    /// <summary>The publisher, when the book names one.</summary>
    public string? Publisher { get; init; }

    /// <summary>The form of the publisher's name a catalogue sorts by.</summary>
    public string? PublisherFileAs { get; init; }

    /// <summary>The series the book is a volume of.</summary>
    public EpubSeries? Series { get; init; }

    /// <summary>
    /// When this edition was last changed. It is written into the package and used as the time of every file in it,
    /// so the same value gives the same bytes. The time of the build is used when omitted.
    /// </summary>
    public DateTimeOffset? Modified { get; init; }

    /// <summary>The side that the next page comes from.</summary>
    public EpubPageProgression PageProgression { get; init; }

    /// <summary>
    /// The writing mode told to reading systems that ask for it outside the style sheets,
    /// such as <c>vertical-rl</c> or <c>horizontal-lr</c>. Nothing is written when omitted.
    /// </summary>
    public string? PrimaryWritingMode { get; init; }

    /// <summary>How reading systems are asked to lay the book out. Nothing is written when omitted.</summary>
    public EpubRendition? Rendition { get; init; }

    /// <summary>
    /// More statements for the metadata of the package, written after the ones made from the other properties,
    /// such as what a store or a reading system asks for. A property with a prefix needs the prefix in <see cref="Prefixes"/>,
    /// unless it is one EPUB reserves (<c>a11y</c>, <c>dcterms</c>, <c>marc</c>, <c>media</c>, <c>onix</c>, <c>rendition</c>, <c>schema</c>, <c>xsd</c>).
    /// </summary>
    public IReadOnlyList<EpubMeta> Meta { get; init; } = [];

    /// <summary>The prefixes that properties in <see cref="Meta"/> and in the reading order use, with the address each stands for.</summary>
    public IReadOnlyDictionary<string, string> Prefixes { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Changes the images of the book on their way in, such as scaling them down to what stores accept.
    /// Images are put in as they are when omitted.
    /// </summary>
    public IBookImages? Images { get; init; }

    /// <summary>
    /// What the book says about how it can be read. Nothing is written when omitted, and stores then treat the
    /// accessibility of the book as unknown.
    /// </summary>
    public EpubAccessibility? Accessibility { get; init; }

    /// <summary>The site path of the cover image, such as <c>/image/cover.png</c>. The book has no cover image when omitted.</summary>
    public string? CoverImage { get; init; }

    /// <summary>The heading of the table of contents in the navigation document.</summary>
    public string ContentsTitle { get; init; } = "Contents";

    /// <summary>
    /// The pages in reading order. Pages of the site that are not listed are read after these, in the order they were mapped.
    /// </summary>
    public IReadOnlyList<EpubSpineItem> Spine { get; init; } = [];

    /// <summary>
    /// Shows runs of text as images, such as emoji. Nothing is replaced when omitted.
    /// The text of <c>title</c>, <c>script</c> and <c>style</c> elements, and of SVG and MathML, is left alone.
    /// The <c>alt</c> of each image is the text it stands for.
    /// </summary>
    public ITextImages? TextImages { get; init; }

    /// <summary>The directory of the site, as an address, that the images of <see cref="TextImages"/> are put in.</summary>
    public string TextImageDirectory { get; init; } = "/image/text/";

    /// <summary>The directory in the package that holds the content, the package document and the navigation document.</summary>
    public string ContentDirectory { get; init; } = "item";
}

/// <summary>The side that the next page of a book comes from.</summary>
public enum EpubPageProgression
{
    /// <summary>Left to the reading system.</summary>
    Default,

    /// <summary>Pages go from left to right, as in a book written horizontally.</summary>
    LeftToRight,

    /// <summary>Pages go from right to left, as in a book written vertically.</summary>
    RightToLeft,
}
