using SkiaSharp;
using SwiboStyle.Ssg.Lint;
using SwiboStyle.Ssg.TextImages;

namespace SwiboStyle.Ssg.Tests;

public sealed class SkiaTextImagesTests
{
    private static readonly SkiaTextImageOptions Options = new()
    {
        EmojiFont = Path.Combine(AppContext.BaseDirectory, "Fonts", "EmojiSubset.ttf"),
        TextFont = Path.Combine(AppContext.BaseDirectory, "Fonts", "TextSubset.ttf"),
    };

    [Theory]
    [InlineData("plain text, ★ and ♪", new string[0])]
    [InlineData("a😀b", new[] { "😀" })]
    [InlineData("👨\u200D👩\u200D👧🇯🇵", new[] { "👨\u200D👩\u200D👧", "🇯🇵" })]
    [InlineData("👍🏽 1\uFE0F\u20E3 #\u20E3 12", new[] { "👍🏽", "1\uFE0F\u20E3", "#\u20E3" })]
    [InlineData("☝🏽 ✌🏽 ✍\uFE0F🏽 ©🏽", new[] { "☝🏽", "✌🏽", "✍\uFE0F🏽", "🏽" })]
    [InlineData("☺ ☺\uFE0F ⌚ ⌚\uFE0E ❤\uFE0F\u200D🔥", new[] { "☺\uFE0F", "⌚", "❤\uFE0F\u200D🔥" })]
    [InlineData("🏴\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F!", new[] { "🏴\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F" })]
    [InlineData("あ゛え\u3099ア゜漢゛", new[] { "あ゛", "え\u3099", "ア゜", "漢゛" })]
    [InlineData("か゛か\u3099は゜が゛ a゛ ゛", new[] { "が゛" })]
    [InlineData("えっ！゛ なに？゛ !゛", new[] { "！゛", "？゛" })]
    public void FindsEmojiAndKanaWithAVoicedMarkThatHasNoCodePoint(string text, string[] expected)
    {
        using var images = new SkiaTextImages(Options);

        Assert.Equal(expected, images.Find(text).Select(run => text.Substring(run.Start, run.Length)));
    }

    [Fact]
    public void LooksOnlyForWhatItHasAFontFor()
    {
        using var emojiOnly = new SkiaTextImages(Options with { TextFont = null });
        using var textOnly = new SkiaTextImages(Options with { EmojiFont = null });
        using var combiningOnly = new SkiaTextImages(Options with { SpacingVoicedMarks = false });

        Assert.Equal([new(2, 2)], emojiOnly.Find("あ゛😀"));
        Assert.Equal([new(0, 2)], textOnly.Find("あ゛😀"));
        Assert.Equal([new(2, 2)], combiningOnly.Find("あ゛あ\u3099"));
    }

    [Fact]
    public void DrawsASpacingMarkOntoAKanaWithAVoicedFormOnlyWhenAsked()
    {
        using var images = new SkiaTextImages(Options with { SpacingMarksOnVoicedKana = true });
        const string Text = "う゛か\u3099は゜あ゛";

        Assert.Equal(["う゛", "は゜", "あ゛"], images.Find(Text).Select(run => Text.Substring(run.Start, run.Length)));
    }

    [Fact]
    public void DrawsAnEmojiAsASquareCroppedToWhatIsDrawn()
    {
        using var images = new SkiaTextImages(Options);

        var single = images.Draw("😀");
        var joined = images.Draw("👨\u200D👩\u200D👧");

        Assert.Equal("emoji", single.Class);
        using var bitmap = SKBitmap.Decode(single.Png);
        Assert.Equal(bitmap.Width, bitmap.Height);
        Assert.InRange(bitmap.Width, 100, 200);
        Assert.Equal(0, bitmap.GetPixel(0, 0).Alpha);
        Assert.Equal(255, bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 4).Alpha);
        Assert.Contains(Pixels(bitmap), pixel => pixel.Alpha == 255 && pixel.Red != pixel.Blue);
        using var joinedBitmap = SKBitmap.Decode(joined.Png);
        Assert.Equal(joinedBitmap.Width, joinedBitmap.Height);
        Assert.NotEqual(single.Png, joined.Png);
        Assert.Equal(single.Png, images.Draw("😀").Png);
    }

    [Fact]
    public void DrawsInShadesOfGrayWhenAsked()
    {
        using var images = new SkiaTextImages(Options with { Grayscale = true, PixelsPerEm = 64 });

        using var bitmap = SKBitmap.Decode(images.Draw("😀").Png);

        Assert.InRange(bitmap.Width, 50, 100);
        Assert.All(Pixels(bitmap), pixel => Assert.True(pixel.Alpha == 0 || (pixel.Red == pixel.Green && pixel.Green == pixel.Blue)));
        Assert.Contains(Pixels(bitmap), pixel => pixel.Alpha == 255);
    }

    [Theory]
    [InlineData("あ゛")]
    [InlineData("あ\u3099")]
    [InlineData("ア゜")]
    public void DrawsAVoicedMarkAtTheTopRightOfTheEmBoxOfTheLetter(string run)
    {
        using var images = new SkiaTextImages(Options);

        var image = images.Draw(run);
        var letterAlone = images.Draw(run[..1] + "\u3099");

        Assert.Equal("voiced-kana", image.Class);
        using var bitmap = SKBitmap.Decode(image.Png);
        Assert.Equal((128, 128), (bitmap.Width, bitmap.Height));
        var ink = Pixels(bitmap).Count(pixel => pixel.Alpha > 128);
        var topRight = Enumerable.Range(0, 40).SelectMany(y => Enumerable.Range(88, 40).Select(x => bitmap.GetPixel(x, y))).Count(pixel => pixel.Alpha > 128);
        Assert.InRange(topRight, 20, ink / 2);
        Assert.Equal(run[1] is '\u309B' or '\u3099', image.Png.SequenceEqual(letterAlone.Png));
    }

    [Fact]
    public void StopsWhenAFontHasNoGlyphForARun()
    {
        using var images = new SkiaTextImages(Options);

        var emoji = Assert.Throws<InvalidOperationException>(() => images.Draw("🎉"));
        var letter = Assert.Throws<InvalidOperationException>(() => images.Draw("え゛"));
        var file = Assert.Throws<InvalidOperationException>(() => new SkiaTextImages(new() { TextFont = Path.Combine(AppContext.BaseDirectory, "RouteMatchingCases.json") }));

        Assert.Contains("'🎉' (U+1F389)", emoji.Message, StringComparison.Ordinal);
        Assert.Contains("U+3048", letter.Message, StringComparison.Ordinal);
        Assert.Contains("cannot be read as a font", file.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("あ゛")]
    [InlineData("ん゛")]
    [InlineData("ん゜")]
    public void KeepsTheMarkClearOfTheLetter(string run)
    {
        using var images = new SkiaTextImages(Options);
        using var typeface = SKTypeface.FromFile(Options.TextFont);
        using var font = new SKFont(typeface, Options.PixelsPerEm);

        using var drawn = SKBitmap.Decode(images.Draw(run).Png);

        Assert.Equal(Strokes(Alone(font, run[0])) + Strokes(Alone(font, run[1])), Strokes(drawn));
    }

    private static SKBitmap Alone(SKFont font, char character)
    {
        var bitmap = new SKBitmap((int)font.Size * 3, (int)font.Size * 3, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        using var path = font.GetGlyphPath(font.GetGlyph(character));
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(font.Size, font.Size * 2);
        canvas.DrawPath(path, paint);
        return bitmap;
    }

    /// <summary>Counts the separate shapes of ink in an image.</summary>
    private static int Strokes(SKBitmap bitmap)
    {
        var seen = new bool[bitmap.Width, bitmap.Height];
        var count = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (seen[x, y] || bitmap.GetPixel(x, y).Alpha < 128)
                {
                    continue;
                }

                count++;
                var open = new Stack<(int X, int Y)>([(x, y)]);
                while (open.TryPop(out var at))
                {
                    if (at.X < 0 || at.Y < 0 || at.X >= bitmap.Width || at.Y >= bitmap.Height || seen[at.X, at.Y] || bitmap.GetPixel(at.X, at.Y).Alpha < 128)
                    {
                        continue;
                    }

                    seen[at.X, at.Y] = true;
                    open.Push((at.X + 1, at.Y));
                    open.Push((at.X - 1, at.Y));
                    open.Push((at.X, at.Y + 1));
                    open.Push((at.X, at.Y - 1));
                }
            }
        }

        return count;
    }

    private static IEnumerable<SKColor> Pixels(SKBitmap bitmap)
        => Enumerable.Range(0, bitmap.Height).SelectMany(y => Enumerable.Range(0, bitmap.Width).Select(x => bitmap.GetPixel(x, y)));

    [Fact]
    public void DrawsTheCharactersABookNamesWithTheFontItNamesForThem()
    {
        var gaiji = new SkiaGaiji(Options.TextFont!, CharacterSet.Of("ん")) { Readings = new Dictionary<string, string> { ["ん"] = "うん" } };
        using var images = new SkiaTextImages(Options with { Gaiji = [gaiji] });
        var text = "aんbあ゛😀";

        var runs = images.Find(text).Select(run => text.Substring(run.Start, run.Length)).ToArray();
        var image = images.Draw("ん");

        Assert.Equal(["ん", "あ゛", "😀"], runs);
        Assert.Equal("gaiji", image.Class);
        Assert.Equal("うん", image.Alt);
        using var bitmap = SKBitmap.Decode(image.Png);
        Assert.Equal((128, 128), (bitmap.Width, bitmap.Height));
        Assert.Contains(bitmap.Pixels, pixel => pixel.Alpha != 0);
    }

    [Fact]
    public void RefusesACharacterTheFontNamedForItLacks()
    {
        using var images = new SkiaTextImages(Options with { Gaiji = [new(Options.TextFont!, CharacterSet.Of("\u8D35"))] });

        var refusal = Assert.Throws<InvalidOperationException>(() => images.Draw("\u8D35"));

        Assert.Contains("U+8D35", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamesTheCharactersItDrawsSoThatAChecksLetsThemPass()
    {
        using var images = new SkiaTextImages(Options with { Gaiji = [new(Options.TextFont!, CharacterSet.Of("\u8D35"))] });
        using var none = new SkiaTextImages(Options with { EmojiFont = null });

        Assert.True(images.Characters.Contains(0x8D35));
        Assert.True(images.Characters.Contains(0x1F600));
        Assert.True(images.Characters.Contains(0xFE0F));
        Assert.False(images.Characters.Contains('1'));
        Assert.False(images.Characters.Contains('ん'));
        Assert.Equal(0, none.Characters.Count);
    }
}
