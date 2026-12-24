using System.Globalization;
using System.Text;

namespace SwiboStyle.Ssg.Epub.Pdf;

/// <summary>Finds the operators of a content stream that set an RGB colour, and what they are replaced with.</summary>
internal static class PdfContent
{
    /// <summary>An operator that sets a fill or stroke colour in RGB, with where it and its operands are.</summary>
    internal readonly record struct RgbOperator(int Start, int End, bool Stroke, string Color);

    /// <summary>
    /// The <c>rg</c> and <c>RG</c> operators of a content stream. The data of inline images is stepped over.
    /// A stream that cannot be read to its end gives what was found before the break.
    /// </summary>
    public static List<RgbOperator> RgbOperators(byte[] content)
    {
        var found = new List<RgbOperator>();
        var lexer = new PdfLexer(content);
        var operands = new List<(int Start, double? Number)>();
        try
        {
            while (!lexer.AtEnd)
            {
                var start = lexer.Position;
                var token = lexer.Read(references: false);
                if (token is not PdfLexer.Keyword keyword)
                {
                    operands.Add((start, token switch { long whole => whole, double real => real, _ => null }));
                    continue;
                }

                if (keyword.Text is "rg" or "RG" && operands.Count >= 3 && operands[^3..] is [{ Number: { } red }, { Number: { } green }, { Number: { } blue }])
                {
                    found.Add(new(operands[^3].Start, lexer.Position, keyword.Text == "RG", Hex(red, green, blue)));
                }
                else if (keyword.Text == "ID")
                {
                    SkipInlineImage(content, lexer);
                }

                operands.Clear();
            }
        }
        catch (PdfFormatException)
        {
        }

        return found;
    }

    /// <summary>The content with the given operators replaced; the text of each is asked for by its colour.</summary>
    public static byte[] Replace(byte[] content, IReadOnlyList<RgbOperator> operators, Func<RgbOperator, string?> replacement)
    {
        using var output = new MemoryStream(content.Length + 64);
        var copied = 0;
        foreach (var one in operators)
        {
            if (replacement(one) is not { } text)
            {
                continue;
            }

            output.Write(content, copied, one.Start - copied);
            output.Write(Encoding.ASCII.GetBytes(text));
            copied = one.End;
        }

        output.Write(content, copied, content.Length - copied);
        return output.ToArray();
    }

    public static string Hex(double red, double green, double blue) =>
        string.Create(CultureInfo.InvariantCulture, $"#{Byte(red):x2}{Byte(green):x2}{Byte(blue):x2}");

    private static int Byte(double value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 255);

    private static void SkipInlineImage(byte[] content, PdfLexer lexer)
    {
        for (var at = lexer.Position + 1; at + 1 < content.Length; at++)
        {
            if (content[at] == (byte)'E' && content[at + 1] == (byte)'I'
                && PdfLexer.IsSpace(content[at - 1])
                && (at + 2 == content.Length || PdfLexer.IsSpace(content[at + 2])))
            {
                lexer.Position = at + 2;
                return;
            }
        }

        lexer.Position = content.Length;
    }
}
