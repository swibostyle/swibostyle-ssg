namespace SwiboStyle.Ssg.TextImages;

/// <summary>What <see cref="SkiaBookImages"/> does to the images of a book.</summary>
public sealed record SkiaBookImageOptions
{
    /// <summary>
    /// The edges to cut off images, such as the bleed of pages drawn for print. The first entry whose pattern matches
    /// the path of an image applies to it.
    /// </summary>
    public IReadOnlyList<SkiaBookImageCrop> Crops { get; init; } = [];

    /// <summary>
    /// The most pixels an image may have (width times height), such as 4,000,000. A larger image is scaled down,
    /// keeping its proportions. No limit when omitted.
    /// </summary>
    public long? MaxPixels { get; init; }

    /// <summary>The longest a side of an image may be, in pixels, such as 3200. A larger image is scaled down. No limit when omitted.</summary>
    public int? MaxSide { get; init; }

    /// <summary>The quality a JPEG image is written at when it is changed, from 1 to 100.</summary>
    public int JpegQuality { get; init; } = 90;
}

/// <summary>The edges to cut off the images a pattern matches.</summary>
/// <param name="Pattern">
/// The site paths of the images, where <c>*</c> stands for any run of characters and <c>?</c> for one, such as <c>/image/page-*.jpg</c>.
/// </param>
/// <param name="X">The pixels to cut off the left and off the right.</param>
/// <param name="Y">The pixels to cut off the top and off the bottom.</param>
public sealed record SkiaBookImageCrop(string Pattern, int X, int Y);
