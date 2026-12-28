using System.Text;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using SwiboStyle.Ssg.Epub;

namespace SwiboStyle.Ssg.TextImages;

/// <summary>
/// Draws emoji, and kana with a voiced mark that no single code point stands for, as images, using SkiaSharp.
/// Set it as <see cref="EpubBook.TextImages"/>.
/// </summary>
public sealed class SkiaTextImages : ITextImages, IDisposable
{
    /// <summary>How far above the bottom of the em box the baseline of Japanese text sits, in em.</summary>
    private const float Descent = 0.12f;

    private readonly SkiaTextImageOptions _options;
    private readonly SKTypeface? _emoji;
    private readonly SKTypeface? _text;

    /// <summary>Loads the fonts that <paramref name="options"/> names.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="SkiaTextImageOptions.PixelsPerEm"/> is not positive.</exception>
    /// <exception cref="InvalidOperationException">A font file cannot be read as a font.</exception>
    public SkiaTextImages(SkiaTextImageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.PixelsPerEm);
        _options = options;
        _emoji = Load(options.EmojiFont);
        _text = Load(options.TextFont);
    }

    /// <inheritdoc />
    public IReadOnlyList<TextImageRun> Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TextRuns.Find(text, emoji: _emoji is not null, voicedMarks: _text is not null, _options.SpacingVoicedMarks, _options.SpacingMarksOnVoicedKana);
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The font has no glyph for the run.</exception>
    public TextImage Draw(string run)
    {
        ArgumentException.ThrowIfNullOrEmpty(run);
        return _text is not null && TextRuns.IsVoiced(run, out var letter, out var semiVoiced)
            ? new TextImage(DrawVoiced(_text, run, letter, semiVoiced), _options.VoicedClass)
            : new TextImage(DrawEmoji(_emoji ?? throw new InvalidOperationException("No emoji font is set."), run), _options.EmojiClass);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _emoji?.Dispose();
        _text?.Dispose();
    }

    private static SKTypeface? Load(string? file)
        => file is null
            ? null
            : SKTypeface.FromFile(file) ?? throw new InvalidOperationException($"{file}: the file cannot be read as a font.");

    private byte[] DrawEmoji(SKTypeface typeface, string run)
    {
        var size = _options.PixelsPerEm;
        using var font = new SKFont(typeface, size);
        using var shaper = new SKShaper(typeface);
        var shaped = shaper.Shape(run, font);
        if (shaped.Codepoints.Length != 1 || shaped.Codepoints[0] == 0)
        {
            throw new InvalidOperationException($"The emoji font has no single glyph for '{run}' ({CodePoints(run)}).");
        }

        using var surface = Surface(size * 3, size * 3);
        using var paint = Paint();
        surface.Canvas.DrawShapedText(shaper, run, size, size * 2, SKTextAlign.Left, font, paint);
        using var pixels = surface.PeekPixels();
        var ink = InkBounds(pixels);
        if (ink.IsEmpty)
        {
            throw new InvalidOperationException($"The emoji font draws nothing for '{run}' ({CodePoints(run)}).");
        }

        var side = Math.Max(ink.Width, ink.Height);
        using var square = Surface(side, side);
        using var cropped = surface.Snapshot(ink);
        square.Canvas.DrawImage(cropped, (side - ink.Width) / 2, (side - ink.Height) / 2, SKSamplingOptions.Default);
        return Encode(square);
    }

    private byte[] DrawVoiced(SKTypeface typeface, string run, Rune letter, bool semiVoiced)
    {
        var size = _options.PixelsPerEm;
        using var font = new SKFont(typeface, size) { Subpixel = true };
        var letterGlyph = Glyph(font, letter.Value, run);
        var markGlyph = Glyph(font, semiVoiced ? 0x309C : 0x309B, run);
        var composedGlyph = Glyph(font, semiVoiced ? 'ぱ' : 'が', run);

        // The mark is put where the font itself puts it on a letter that has one: at the top right corner of what it draws.
        var composed = Bounds(font, composedGlyph);
        var mark = Bounds(font, markGlyph);
        var baseline = size * (1 - Descent);

        var apart = Apart(font, letterGlyph, markGlyph, composed.Right - mark.Right, baseline + composed.Top - mark.Top, baseline, size);

        using var surface = Surface(size, size);
        using var paint = Paint();
        DrawGlyph(surface.Canvas, font, letterGlyph, apart.Letter.X, apart.Letter.Y, paint);
        DrawGlyph(surface.Canvas, font, markGlyph, apart.Mark.X, apart.Mark.Y, paint);
        return Encode(surface);
    }

    /// <summary>
    /// Gives where to draw the letter and the mark so that they do not touch: where they are when they are clear of each other there,
    /// or else with the mark moved up and to the right by the least that clears it. The mark moves as far as the image allows,
    /// and the letter gives way down and to the left for the rest. When nothing clears it, they go as far apart as the image allows.
    /// </summary>
    private static (SKPoint Letter, SKPoint Mark) Apart(SKFont font, ushort letterGlyph, ushort markGlyph, float x, float y, float baseline, int size)
    {
        using var letter = font.GetGlyphPath(letterGlyph);
        using var mark = font.GetGlyphPath(markGlyph);
        if (letter is null || mark is null)
        {
            return (new(0, baseline), new(x, y));
        }

        letter.Transform(SKMatrix.CreateTranslation(0, baseline));
        var (ink, markInk) = (letter.TightBounds, mark.TightBounds);
        var step = size / 64f;
        var markRight = Steps((size - (x + markInk.Right)) / step);
        var markUp = Steps((y + markInk.Top) / step);
        var right = markRight + Steps(ink.Left / step);
        var up = markUp + Steps((size - ink.Bottom) / step);

        // The letter is taken one step wider all round, so that what clears it is also seen apart from it.
        using var outline = new SKPaint { Style = SKPaintStyle.StrokeAndFill, StrokeWidth = step * 2 };
        using var around = outline.GetFillPath(letter) ?? new SKPath(letter);

        (int Right, int Up)? nearest = null;
        for (var moveRight = 0; moveRight <= right; moveRight++)
        {
            for (var moveUp = 0; moveUp <= up; moveUp++)
            {
                if (nearest is { } found && (moveRight * moveRight) + (moveUp * moveUp) >= (found.Right * found.Right) + (found.Up * found.Up))
                {
                    continue;
                }

                using var placed = new SKPath(mark);
                placed.Transform(SKMatrix.CreateTranslation(x + (moveRight * step), y - (moveUp * step)));
                using var shared = placed.Op(around, SKPathOp.Intersect);
                if (shared is null || shared.IsEmpty)
                {
                    nearest = (moveRight, moveUp);
                }
            }
        }

        var (byRight, byUp) = nearest ?? (right, up);
        var (markByRight, markByUp) = (Math.Min(byRight, markRight), Math.Min(byUp, markUp));
        return (
            new((markByRight - byRight) * step, baseline + ((byUp - markByUp) * step)),
            new(x + (markByRight * step), y - (markByUp * step)));

        static int Steps(float room) => (int)Math.Max(0, Math.Floor(room));
    }

    private static ushort Glyph(SKFont font, int codePoint, string run)
        => font.GetGlyph(codePoint) is not 0 and var glyph
            ? glyph
            : throw new InvalidOperationException($"The text font has no glyph for U+{codePoint:X4}, which '{run}' needs.");

    private static void DrawGlyph(SKCanvas canvas, SKFont font, ushort glyph, float x, float y, SKPaint paint)
    {
        using var path = font.GetGlyphPath(glyph);
        if (path is not null)
        {
            canvas.Save();
            canvas.Translate(x, y);
            canvas.DrawPath(path, paint);
            canvas.Restore();
        }
    }

    private static SKRect Bounds(SKFont font, ushort glyph)
    {
        using var path = font.GetGlyphPath(glyph) ?? throw new InvalidOperationException("The text font has a glyph without an outline.");
        return path.TightBounds;
    }

    private static SKSurface Surface(int width, int height)
    {
        var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul))
            ?? throw new InvalidOperationException("The drawing surface could not be made.");
        surface.Canvas.Clear(SKColors.Transparent);
        return surface;
    }

    private SKPaint Paint()
    {
        var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        if (_options.Grayscale)
        {
            paint.ColorFilter = SKColorFilter.CreateColorMatrix(
            [
                0.2126f, 0.7152f, 0.0722f, 0, 0,
                0.2126f, 0.7152f, 0.0722f, 0, 0,
                0.2126f, 0.7152f, 0.0722f, 0, 0,
                0, 0, 0, 1, 0,
            ]);
        }

        return paint;
    }

    private static SKRectI InkBounds(SKPixmap pixels)
    {
        int left = pixels.Width, top = pixels.Height, right = -1, bottom = -1;
        var bytes = pixels.GetPixelSpan();
        for (var y = 0; y < pixels.Height; y++)
        {
            for (var x = 0; x < pixels.Width; x++)
            {
                if (bytes[(((y * pixels.Width) + x) * 4) + 3] != 0)
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return right < 0 ? SKRectI.Empty : new SKRectI(left, top, right + 1, bottom + 1);
    }

    private static byte[] Encode(SKSurface surface)
    {
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string CodePoints(string run)
        => string.Join(' ', run.EnumerateRunes().Select(rune => $"U+{rune.Value:X4}"));
}
