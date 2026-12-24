using System.Globalization;
using System.Text;

namespace SwiboStyle.Ssg.Epub.Pdf;

/// <summary>Reads PDF objects from bytes, starting at a position that moves on as objects are read.</summary>
internal sealed class PdfLexer(byte[] data, int position = 0)
{
    /// <summary>What an operator or a keyword such as <c>obj</c> reads as.</summary>
    internal sealed record Keyword(string Text);

    private static readonly object EndOfArray = new();
    private static readonly object EndOfDictionary = new();

    public int Position { get; set; } = position;

    public bool AtEnd
    {
        get
        {
            SkipSpace();
            return Position >= data.Length;
        }
    }

    public static bool IsSpace(byte value) => value is 0 or 9 or 10 or 12 or 13 or 32;

    public static bool IsDelimiter(byte value) => value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    public void SkipSpace()
    {
        while (Position < data.Length)
        {
            if (IsSpace(data[Position]))
            {
                Position++;
            }
            else if (data[Position] == (byte)'%')
            {
                while (Position < data.Length && data[Position] is not (10 or 13))
                {
                    Position++;
                }
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>
    /// The next object. Numbers are <see cref="long"/> or <see cref="double"/>; two integers and <c>R</c> are read
    /// as a reference when <paramref name="references"/> is set (it is not inside a content stream).
    /// </summary>
    public object? Read(bool references = true)
    {
        var value = ReadToken(references);
        return ReferenceEquals(value, EndOfArray) || ReferenceEquals(value, EndOfDictionary)
            ? throw new PdfFormatException($"An array or a dictionary is closed at byte {Position} that was not opened.")
            : value;
    }

    private object? ReadToken(bool references)
    {
        SkipSpace();
        if (Position >= data.Length)
        {
            throw new PdfFormatException("The file ends in the middle of an object.");
        }

        var first = data[Position];
        switch (first)
        {
            case (byte)'/':
                Position++;
                return new PdfName(ReadName());
            case (byte)'(':
                return new PdfString(ReadLiteralString());
            case (byte)'[':
                Position++;
                var array = new List<object?>();
                while (true)
                {
                    var item = ReadToken(references);
                    if (ReferenceEquals(item, EndOfArray))
                    {
                        return array;
                    }

                    array.Add(ReferenceEquals(item, EndOfDictionary) ? throw new PdfFormatException($"'>>' inside an array at byte {Position}.") : item);
                }

            case (byte)']':
                Position++;
                return EndOfArray;
            case (byte)'<' when Position + 1 < data.Length && data[Position + 1] == (byte)'<':
                Position += 2;
                var dictionary = new PdfDictionary();
                while (true)
                {
                    var key = ReadToken(references);
                    if (ReferenceEquals(key, EndOfDictionary))
                    {
                        return dictionary;
                    }

                    if (key is not PdfName name)
                    {
                        throw new PdfFormatException($"A dictionary has a key that is not a name near byte {Position}.");
                    }

                    dictionary[name.Value] = Read(references);
                }

            case (byte)'<':
                return new PdfString(ReadHexString());
            case (byte)'>' when Position + 1 < data.Length && data[Position + 1] == (byte)'>':
                Position += 2;
                return EndOfDictionary;
            case (byte)'{' or (byte)'}':
                Position++;
                return new Keyword(((char)first).ToString());
        }

        var start = Position;
        while (Position < data.Length && !IsSpace(data[Position]) && !IsDelimiter(data[Position]))
        {
            Position++;
        }

        if (Position == start)
        {
            throw new PdfFormatException($"Unexpected '{(char)first}' at byte {start}.");
        }

        var text = Encoding.ASCII.GetString(data, start, Position - start);
        if (first is (byte)'+' or (byte)'-' or (byte)'.' or (>= (byte)'0' and <= (byte)'9'))
        {
            if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole))
            {
                return references && whole >= 0 && TryReadReference((int)whole) is { } reference ? reference : whole;
            }

            if (double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var real))
            {
                return real;
            }
        }

        return text switch
        {
            "true" => true,
            "false" => false,
            "null" => null,
            _ => new Keyword(text),
        };
    }

    private PdfReference? TryReadReference(int number)
    {
        var mark = Position;
        SkipSpace();
        var start = Position;
        while (Position < data.Length && data[Position] is >= (byte)'0' and <= (byte)'9')
        {
            Position++;
        }

        if (Position > start && Position - start <= 5)
        {
            var generation = int.Parse(Encoding.ASCII.GetString(data, start, Position - start), CultureInfo.InvariantCulture);
            SkipSpace();
            if (Position < data.Length && data[Position] == (byte)'R' && (Position + 1 == data.Length || IsSpace(data[Position + 1]) || IsDelimiter(data[Position + 1])))
            {
                Position++;
                return new PdfReference(number, generation);
            }
        }

        Position = mark;
        return null;
    }

    private string ReadName()
    {
        var bytes = new List<byte>();
        while (Position < data.Length && !IsSpace(data[Position]) && !IsDelimiter(data[Position]))
        {
            if (data[Position] == (byte)'#' && Position + 2 < data.Length && Hex(data[Position + 1]) >= 0 && Hex(data[Position + 2]) >= 0)
            {
                bytes.Add((byte)((Hex(data[Position + 1]) << 4) | Hex(data[Position + 2])));
                Position += 3;
            }
            else
            {
                bytes.Add(data[Position++]);
            }
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private byte[] ReadLiteralString()
    {
        var bytes = new List<byte>();
        var depth = 0;
        Position++;
        while (true)
        {
            if (Position >= data.Length)
            {
                throw new PdfFormatException("The file ends in the middle of a string.");
            }

            var value = data[Position++];
            if (value == (byte)'\\' && Position < data.Length)
            {
                var escaped = data[Position++];
                switch (escaped)
                {
                    case (byte)'n': bytes.Add(10); break;
                    case (byte)'r': bytes.Add(13); break;
                    case (byte)'t': bytes.Add(9); break;
                    case (byte)'b': bytes.Add(8); break;
                    case (byte)'f': bytes.Add(12); break;
                    case 13:
                        if (Position < data.Length && data[Position] == 10)
                        {
                            Position++;
                        }

                        break;
                    case 10: break;
                    case >= (byte)'0' and <= (byte)'7':
                        var code = escaped - '0';
                        for (var more = 0; more < 2 && Position < data.Length && data[Position] is >= (byte)'0' and <= (byte)'7'; more++)
                        {
                            code = (code << 3) | (data[Position++] - '0');
                        }

                        bytes.Add((byte)code);
                        break;
                    default: bytes.Add(escaped); break;
                }
            }
            else if (value == (byte)'(')
            {
                depth++;
                bytes.Add(value);
            }
            else if (value == (byte)')')
            {
                if (depth-- == 0)
                {
                    return bytes.ToArray();
                }

                bytes.Add(value);
            }
            else
            {
                bytes.Add(value);
            }
        }
    }

    private byte[] ReadHexString()
    {
        var bytes = new List<byte>();
        var high = -1;
        Position++;
        while (true)
        {
            if (Position >= data.Length)
            {
                throw new PdfFormatException("The file ends in the middle of a string.");
            }

            var value = data[Position++];
            if (value == (byte)'>')
            {
                if (high >= 0)
                {
                    bytes.Add((byte)(high << 4));
                }

                return bytes.ToArray();
            }

            var digit = Hex(value);
            if (digit < 0)
            {
                continue;
            }

            if (high < 0)
            {
                high = digit;
            }
            else
            {
                bytes.Add((byte)((high << 4) | digit));
                high = -1;
            }
        }
    }

    private static int Hex(byte value) => value switch
    {
        >= (byte)'0' and <= (byte)'9' => value - '0',
        >= (byte)'a' and <= (byte)'f' => value - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => value - 'A' + 10,
        _ => -1,
    };
}
