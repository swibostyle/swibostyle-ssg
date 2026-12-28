using SkiaSharp;
using SwiboStyle.Ssg.Epub;
using SwiboStyle.Ssg.TextImages;

namespace SwiboStyle.Ssg.Tests;

public sealed class SkiaBookImagesTests
{
    [Fact]
    public void LeavesAnImageAloneWhenNothingAppliesToIt()
    {
        var images = new SkiaBookImages(new() { MaxPixels = 1_000_000, MaxSide = 2000, Crops = [new("/image/page-*.png", 10, 10)] });

        Assert.Null(images.Process(Png("/image/cover.png", 800, 1000)));
        Assert.Null(images.Process(new BookImageSource("/image/figure.svg", "image/svg+xml", [1, 2, 3])));
    }

    [Theory]
    [InlineData(2000, 3000, 816, 1224)]
    [InlineData(3000, 2000, 1224, 816)]
    public void ScalesDownToTheMostPixelsKeepingTheProportions(int width, int height, int expectedWidth, int expectedHeight)
    {
        var images = new SkiaBookImages(new() { MaxPixels = 1_000_000 });

        using var result = SKBitmap.Decode(images.Process(Png("/image/page.png", width, height)));

        Assert.Equal((expectedWidth, expectedHeight), (result.Width, result.Height));
        Assert.True((long)result.Width * result.Height <= 1_000_000);
    }

    [Fact]
    public void ScalesDownToTheLongestSide()
    {
        var images = new SkiaBookImages(new() { MaxSide = 500 });

        using var result = SKBitmap.Decode(images.Process(Png("/image/wide.png", 2000, 400)));

        Assert.Equal((500, 100), (result.Width, result.Height));
    }

    [Fact]
    public void KeepsWithinTheMostPixelsWhenOneSideIsDownToOnePixel()
    {
        var images = new SkiaBookImages(new() { MaxPixels = 100 });

        using var result = SKBitmap.Decode(images.Process(Png("/image/rule.png", 1, 1000)));

        Assert.Equal((1, 100), (result.Width, result.Height));
    }

    [Fact]
    public void ShowsAPhotographTheWayItsOrientationSays()
    {
        using var stored = new SKBitmap(40, 20);
        using (var canvas = new SKCanvas(stored))
        {
            canvas.Clear(SKColors.Blue);
            canvas.DrawRect(0, 0, 20, 20, new SKPaint { Color = SKColors.Red });
        }

        using var data = stored.Encode(SKEncodedImageFormat.Jpeg, 100);
        var jpeg = data.ToArray();
        byte[] turnedToTheRight =
        [
            0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'I', (byte)'I', 0x2A, 0, 8, 0, 0, 0,
            1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0,
            0, 0, 0, 0,
        ];
        var images = new SkiaBookImages(new() { MaxSide = 20 });

        using var result = SKBitmap.Decode(images.Process(new BookImageSource("/image/photo.jpg", "image/jpeg", [.. jpeg[..2], .. turnedToTheRight, .. jpeg[2..]])));

        Assert.Equal((10, 20), (result.Width, result.Height));
        Assert.True(result.GetPixel(5, 2) is { Red: > 200, Blue: < 60 });
        Assert.True(result.GetPixel(5, 17) is { Blue: > 200, Red: < 60 });
    }

    [Fact]
    public void CutsTheEdgesOffImagesThatAPatternMatches()
    {
        var images = new SkiaBookImages(new() { Crops = [new("/image/page-*.png", 20, 30), new("/image/*", 1, 1)] });

        using var result = SKBitmap.Decode(images.Process(Png("/image/page-001.png", 200, 300)));

        Assert.Equal((160, 240), (result.Width, result.Height));
        Assert.Equal(SKColors.Red, result.GetPixel(0, 0));
        Assert.Equal(SKColors.Red, result.GetPixel(159, 239));
    }

    [Fact]
    public void KeepsTheFormatOfAnImage()
    {
        var images = new SkiaBookImages(new() { MaxSide = 100 });
        using var bitmap = new SKBitmap(400, 200);
        bitmap.Erase(SKColors.Green);
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);

        var result = images.Process(new BookImageSource("/image/photo.jpg", "image/jpeg", jpeg.ToArray()))!;

        using var codec = SKCodec.Create(new SKMemoryStream(result));
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        Assert.Equal((100, 50), (codec.Info.Width, codec.Info.Height));
    }

    [Fact]
    public void StopsOnAnImageItCannotReadOrACropThatLeavesNothing()
    {
        var images = new SkiaBookImages(new() { Crops = [new("/image/small.png", 60, 0)] });

        var unreadable = Assert.Throws<InvalidOperationException>(() => images.Process(new BookImageSource("/image/broken.png", "image/png", [1, 2, 3])));
        var nothing = Assert.Throws<InvalidOperationException>(() => images.Process(Png("/image/small.png", 100, 100)));

        Assert.Contains("/image/broken.png", unreadable.Message, StringComparison.Ordinal);
        Assert.Contains("leaves nothing", nothing.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkiaBookImages(new() { MaxPixels = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkiaBookImages(new() { JpegQuality = 101 }));
    }

    /// <summary>An image with a blue border, 20 pixels wide and 30 high, around red.</summary>
    private static BookImageSource Png(string path, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Blue);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = SKColors.Red })
        {
            canvas.DrawRect(new SKRect(20, 30, width - 20, height - 30), paint);
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return new BookImageSource(path, "image/png", data.ToArray());
    }
}
