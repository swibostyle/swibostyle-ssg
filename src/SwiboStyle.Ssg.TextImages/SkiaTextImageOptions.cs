namespace SwiboStyle.Ssg.TextImages;

/// <summary>What <see cref="SkiaTextImages"/> draws, and with which fonts.</summary>
public sealed record SkiaTextImageOptions
{
    /// <summary>
    /// The font file that emoji are drawn with, such as a color emoji font. Emoji are left as text when omitted.
    /// </summary>
    public string? EmojiFont { get; init; }

    /// <summary>
    /// The font file of the body text, which kana with a voiced mark are drawn with (<c>あ゛</c>, where no single
    /// code point stands for the pair). A mark after a kanji, or after a full-width <c>！</c> or <c>？</c>, is drawn the same way.
    /// Such pairs are left as text when omitted.
    /// </summary>
    public string? TextFont { get; init; }

    /// <summary>
    /// Whether a voiced mark typed as a character of its own (<c>゛</c> U+309B, <c>゜</c> U+309C) is drawn onto the
    /// letter before it, as the combining marks (U+3099, U+309A) are.
    /// </summary>
    public bool SpacingVoicedMarks { get; init; } = true;

    /// <summary>
    /// Whether a voiced mark typed as a character of its own is also drawn onto a kana that has a voiced form of its own
    /// (<c>う゛</c>, which could be typed as <c>ゔ</c>). Off, such a pair stays text and the mark shows apart from the letter;
    /// on, it looks the same as the pairs around it that are drawn. The combining marks are never drawn onto such a kana,
    /// because a reading system already shows them as the single form.
    /// </summary>
    public bool SpacingMarksOnVoicedKana { get; init; }

    /// <summary>
    /// Characters that are drawn with a font of their own, one image for each: characters the body font lacks,
    /// or that reading systems are not trusted to have, such as a character of another language or a rare form
    /// of a kanji. A character in more than one entry is drawn with the font of the first.
    /// </summary>
    public IReadOnlyList<SkiaGaiji> Gaiji { get; init; } = [];

    /// <summary>The height in pixels that one em of text is drawn at.</summary>
    public int PixelsPerEm { get; init; } = 128;

    /// <summary>Whether images are drawn in shades of gray, for a book that is printed without color.</summary>
    public bool Grayscale { get; init; }

    /// <summary>The class of the image of an emoji. The image is a square cropped to what is drawn.</summary>
    public string EmojiClass { get; init; } = "emoji";

    /// <summary>
    /// The class of the image of a kana with a voiced mark. The image is the em box of the letter:
    /// one em wide and high, with the baseline 0.12 em above its bottom edge.
    /// </summary>
    public string VoicedClass { get; init; } = "voiced-kana";

    /// <summary>The class of the image of a character of <see cref="Gaiji"/>. The image is the em box of the character, as for a kana with a voiced mark.</summary>
    public string GaijiClass { get; init; } = "gaiji";
}
