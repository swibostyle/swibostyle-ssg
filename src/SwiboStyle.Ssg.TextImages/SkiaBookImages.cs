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
        var turned = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var (shownWidth, shownHeight) = turned ? (codec.Info.Height, codec.Info.Width) : (codec.Info.Width, codec.Info.Height);
        var (width, height) = (shownWidth - (2 * (crop?.X ?? 0)), shownHeight - (2 * (crop?.Y ?? 0)));
        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException($"{image.Path}: cutting {crop!.X} and {crop.Y} pixels off each edge leaves nothing of an image of {shownWidth} by {shownHeight}.");
        }

        var (targetWidth, targetHeight) = Fit(width, height);
        var cropped = crop is { X: > 0 } or { Y: > 0 };
        var scaled = (targetWidth, targetHeight) != (width, height);
        if (!cropped && !scaled)
        {
            return null;
        }

        using var source = SKBitmap.Decode(codec) ?? throw new InvalidOperationException($"{image.Path}: the image cannot be read.");
        using var target = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, source.ColorType, source.AlphaType, source.ColorSpace));
        using (var canvas = new SKCanvas(target))
        using (var whole = SKImage.FromBitmap(source))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)targetWidth / width, (float)targetHeight / height);
            canvas.Translate(-(crop?.X ?? 0), -(crop?.Y ?? 0));
            canvas.Concat(Upright(codec.EncodedOrigin, shownWidth, shownHeight));
            canvas.DrawImage(whole, 0, 0, scaled ? new SKSamplingOptions(SKCubicResampler.Mitchell) : SKSamplingOptions.Default);
        }

        using var encoded = target.Encode(known, known == SKEncodedImageFormat.Jpeg ? _options.JpegQuality : 100)
            ?? throw new InvalidOperationException($"{image.Path}: the image could not be written.");
        return encoded.ToArray();
    }

    /// <summary>Gives the largest size within the limits that keeps the proportions, never larger than the image.</summary>
    private (int Width, int Height) Fit(int width, int height)
    {
        var scale = Math.Min(
            1.0,
            Math.Min(
                _options.MaxPixels is { } pixels ? Math.Sqrt((double)pixels / ((double)width * height)) : 1.0,
                _options.MaxSide is { } side ? (double)side / Math.Max(width, height) : 1.0));
        if (scale >= 1.0)
        {
            return (width, height);
        }

        var (fitWidth, fitHeight) = (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
        if (_options.MaxPixels is { } limit && (long)fitWidth * fitHeight > limit)
        {
            // One side was held at one pixel, so the other has to give way alone.
            return fitWidth >= fitHeight ? ((int)Math.Max(1, limit / fitHeight), fitHeight) : (fitWidth, (int)Math.Max(1, limit / fitWidth));
        }

        return (fitWidth, fitHeight);
    }

    /// <summary>Gives the transform that turns the stored pixels the way the image is meant to be shown.</summary>
    private static SKMatrix Upright(SKEncodedOrigin origin, int width, int height) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
        _ => SKMatrix.Identity,
    };
}
