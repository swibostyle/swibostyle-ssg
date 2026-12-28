using System.IO.Enumeration;
using SkiaSharp;
using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.TextImages;

/// <summary>
/// Cuts edges off the PNG and JPEG images of a book and scales them down to given limits, using SkiaSharp.
/// Set it as <see cref="EpubBook.Images"/>. Images of other formats, and images that need no change, go in as they are.
/// </summary>
public sealed class SkiaBookImages : IBookImages
{
    private readonly SkiaBookImageOptions _options;

    /// <summary>Checks <paramref name="options"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive, a crop is negative, or the quality is not from 1 to 100.</exception>
    public SkiaBookImages(SkiaBookImageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.MaxPixels is { } pixels)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixels);
        }

        if (options.MaxSide is { } side)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(side);
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(options.JpegQuality, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.JpegQuality, 100);
        foreach (var crop in options.Crops)
        {
            ArgumentException.ThrowIfNullOrEmpty(crop.Pattern);
            ArgumentOutOfRangeException.ThrowIfNegative(crop.X);
            ArgumentOutOfRangeException.ThrowIfNegative(crop.Y);
        }

        _options = options;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The image cannot be read, or a crop leaves nothing of it.</exception>
    public byte[]? Process(BookImageSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var format = image.MediaType switch
        {
            "image/png" => SKEncodedImageFormat.Png,
            "image/jpeg" => SKEncodedImageFormat.Jpeg,
            _ => (SKEncodedImageFormat?)null,
        };
        if (format is not { } known)
        {
            return null;
        }

        var crop = _options.Crops.FirstOrDefault(entry => FileSystemName.MatchesSimpleExpression(entry.Pattern, image.Path, ignoreCase: false));
        using var codec = SKCodec.Create(new SKMemoryStream(image.Content))
            ?? throw new InvalidOperationException($"{image.Path}: the image cannot be read.");
        var (width, height) = (codec.Info.Width - (2 * (crop?.X ?? 0)), codec.Info.Height - (2 * (crop?.Y ?? 0)));
        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException($"{image.Path}: cutting {crop!.X} and {crop.Y} pixels off each edge leaves nothing of an image of {codec.Info.Width} by {codec.Info.Height}.");
        }

        var scale = Math.Min(
            1.0,
            Math.Min(
                _options.MaxPixels is { } pixels ? Math.Sqrt((double)pixels / ((double)width * height)) : 1.0,
                _options.MaxSide is { } side ? (double)side / Math.Max(width, height) : 1.0));
        var cropped = crop is { X: > 0 } or { Y: > 0 };
        if (!cropped && scale >= 1.0)
        {
            return null;
        }

        using var source = SKBitmap.Decode(codec) ?? throw new InvalidOperationException($"{image.Path}: the image cannot be read.");
        var (targetWidth, targetHeight) = scale >= 1.0
            ? (width, height)
            : (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
        using var target = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, source.ColorType, source.AlphaType, source.ColorSpace));
        using (var canvas = new SKCanvas(target))
        using (var whole = SKImage.FromBitmap(source))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(
                whole,
                new SKRect(crop?.X ?? 0, crop?.Y ?? 0, (crop?.X ?? 0) + width, (crop?.Y ?? 0) + height),
                new SKRect(0, 0, targetWidth, targetHeight),
                scale >= 1.0 ? SKSamplingOptions.Default : new SKSamplingOptions(SKCubicResampler.Mitchell));
        }

        using var encoded = target.Encode(known, known == SKEncodedImageFormat.Jpeg ? _options.JpegQuality : 100)
            ?? throw new InvalidOperationException($"{image.Path}: the image could not be written.");
        return encoded.ToArray();
    }
}
