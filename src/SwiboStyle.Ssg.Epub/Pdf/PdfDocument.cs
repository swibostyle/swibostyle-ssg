using System.IO.Compression;
using System.Text;

namespace SwiboStyle.Ssg.Epub.Pdf;

/// <summary>
/// A PDF file, read as far as looking at it and adding to it need: the cross-reference data (tables and streams,
/// with earlier revisions), objects in object streams, and streams with the common filters.
/// </summary>
internal sealed class PdfDocument
{
    private readonly byte[] _data;
    private readonly Dictionary<int, Entry> _entries = [];
    private readonly Dictionary<int, object?> _objects = [];
    private readonly Dictionary<int, List<object?>> _unpacked = [];

    private PdfDocument(byte[] data)
    {
        _data = data;
        var start = LastIndexOf("startxref"u8);
        if (start < 0 || !data.AsSpan().StartsWith("%PDF-"u8))
        {
            throw new PdfFormatException("The file is not a PDF: it lacks the header or the pointer to its cross-reference data.");
        }

        var lexer = new PdfLexer(data, start + 9);
        StartXref = lexer.Read() is long offset ? (int)offset : throw new PdfFormatException("The pointer to the cross-reference data is not a number.");
        Trailer = ReadCrossReferences(StartXref, []) ?? throw new PdfFormatException("The cross-reference data has no trailer.");
        if (Trailer.Contains("Encrypt"))
        {
            throw new PdfFormatException("The file is encrypted.");
        }

        Size = Math.Max(Trailer["Size"] is long size ? (int)size : 0, _entries.Keys.DefaultIfEmpty().Max() + 1);
    }

    /// <summary>
    /// Where an object is: at an offset of the file, or at an index of an object stream; neither when it is free.
    /// The newest revision is read first, and what it says about an object is not replaced by an older one.
    /// </summary>
    private readonly record struct Entry(int Offset, int Stream, int Index)
    {
        public static Entry Free => new(-1, -1, 0);

        public static Entry At(int offset) => new(offset, -1, 0);

        public static Entry In(int stream, int index) => new(-1, stream, index);
    }

    /// <summary>The bytes of the file.</summary>
    public ReadOnlySpan<byte> Data => _data;

    /// <summary>The trailer of the newest revision.</summary>
    public PdfDictionary Trailer { get; }

    /// <summary>Where the newest cross-reference data starts.</summary>
    public int StartXref { get; }

    /// <summary>One more than the highest object number.</summary>
    public int Size { get; }

    public static PdfDocument Open(string file) => new(File.ReadAllBytes(file));

    public static PdfDocument Open(byte[] data) => new(data);

    /// <summary>The catalog of the document.</summary>
    public PdfDictionary Catalog => Resolve(Trailer["Root"]) as PdfDictionary ?? throw new PdfFormatException("The file has no catalog.");

    /// <summary>The object a value stands for: the value itself, or what a reference leads to.</summary>
    public object? Resolve(object? value)
    {
        for (var hops = 0; value is PdfReference reference; hops++)
        {
            if (hops > 32)
            {
                throw new PdfFormatException($"Object {reference.Number} refers to itself.");
            }

            value = Get(reference.Number);
        }

        return value;
    }

    /// <summary>The dictionary a value stands for; that of the stream when it is one. Null when it is something else.</summary>
    public PdfDictionary? Dictionary(object? value) => Resolve(value) switch
    {
        PdfDictionary dictionary => dictionary,
        PdfStream stream => stream.Dictionary,
        _ => null,
    };

    /// <summary>The indirect object of a number; null when the file has none.</summary>
    public object? Get(int number)
    {
        if (_objects.TryGetValue(number, out var known))
        {
            return known;
        }

        object? value = null;
        if (_entries.TryGetValue(number, out var entry))
        {
            if (entry.Stream >= 0)
            {
                var objects = Unpack(entry.Stream);
                value = entry.Index < objects.Count ? objects[entry.Index] : null;
            }
            else
            {
                value = ReadIndirect(entry.Offset, number);
            }
        }

        _objects[number] = value;
        return value;
    }

    /// <summary>The pages in order, each with the resources it inherits and its number in the file.</summary>
    public IEnumerable<(PdfDictionary Page, PdfReference Reference, PdfDictionary Inherited)> Pages()
    {
        var seen = new HashSet<int>();
        return Walk(Catalog["Pages"], new PdfDictionary());

        IEnumerable<(PdfDictionary, PdfReference, PdfDictionary)> Walk(object? node, PdfDictionary inherited)
        {
            if (node is not PdfReference reference || !seen.Add(reference.Number) || Resolve(node) is not PdfDictionary dictionary)
            {
                yield break;
            }

            var passed = inherited.Clone();
            foreach (var key in (string[])["Resources", "MediaBox", "CropBox", "Rotate"])
            {
                if (dictionary.Contains(key))
                {
                    passed[key] = dictionary[key];
                }
            }

            if (Resolve(dictionary["Kids"]) is List<object?> kids && !dictionary.IsName("Type", "Page"))
            {
                foreach (var kid in kids)
                {
                    foreach (var page in Walk(kid, passed))
                    {
                        yield return page;
                    }
                }
            }
            else
            {
                yield return (dictionary, reference, passed);
            }
        }
    }

    /// <summary>The bytes of a stream as the file holds them.</summary>
    public ReadOnlySpan<byte> Raw(PdfStream stream) => _data.AsSpan(stream.Start, stream.Length);

    /// <summary>The bytes of a stream with its filters undone; null when a filter is not one this library undoes.</summary>
    public byte[]? Decode(PdfStream stream)
    {
        var bytes = Raw(stream).ToArray();
        var filters = Resolve(stream.Dictionary["Filter"]) switch
        {
            PdfName one => [one],
            List<object?> many => many.Select(Resolve).ToList(),
            _ => [],
        };
        var parameters = Resolve(stream.Dictionary["DecodeParms"]) switch
        {
            List<object?> many => many.Select(Resolve).ToList(),
            { } one => [one],
            _ => [],
        };
        for (var index = 0; index < filters.Count; index++)
        {
            var parameter = index < parameters.Count ? parameters[index] as PdfDictionary : null;
            switch ((filters[index] as PdfName)?.Value)
            {
                case "FlateDecode" or "Fl":
                    bytes = Predicted(Inflate(bytes), parameter);
                    break;
                case "ASCIIHexDecode" or "AHx":
                    bytes = ((PdfString)new PdfLexer([(byte)'<', .. bytes.TakeWhile(value => value != (byte)'>'), (byte)'>']).Read()!).Bytes;
                    break;
                default:
                    return null;
            }
        }

        return bytes;
    }

    private static byte[] Inflate(byte[] bytes)
    {
        using var output = new MemoryStream();
        try
        {
            using var inflater = new ZLibStream(new MemoryStream(bytes), CompressionMode.Decompress);
            inflater.CopyTo(output);
        }
        catch (InvalidDataException) when (output.Length > 0)
        {
        }
        catch (InvalidDataException broken)
        {
            throw new PdfFormatException($"A compressed stream cannot be read: {broken.Message}");
        }

        return output.ToArray();
    }

    /// <summary>Undoes the PNG predictors, which cross-reference streams and object streams usually use.</summary>
    private static byte[] Predicted(byte[] bytes, PdfDictionary? parameters)
    {
        var predictor = parameters?["Predictor"] is long value ? (int)value : 1;
        if (predictor < 10)
        {
            return predictor == 1 ? bytes : throw new PdfFormatException("A stream uses a predictor that is not supported.");
        }

        var colors = parameters?["Colors"] is long c ? (int)c : 1;
        var bits = parameters?["BitsPerComponent"] is long b ? (int)b : 8;
        var columns = parameters?["Columns"] is long w ? (int)w : 1;
        var pixel = Math.Max(1, colors * bits / 8);
        var row = ((colors * bits * columns) + 7) / 8;
        var output = new byte[bytes.Length / (row + 1) * row];
        for (int line = 0, read = 0; read + row < bytes.Length; line++, read += row + 1)
        {
            var type = bytes[read];
            var at = line * row;
            for (var index = 0; index < row; index++)
            {
                int left = index >= pixel ? output[at + index - pixel] : 0;
                int up = line > 0 ? output[at - row + index] : 0;
                int corner = line > 0 && index >= pixel ? output[at - row + index - pixel] : 0;
                var raw = bytes[read + 1 + index];
                output[at + index] = (byte)(type switch
                {
                    0 => raw,
                    1 => raw + left,
                    2 => raw + up,
                    3 => raw + ((left + up) / 2),
                    4 => raw + Paeth(left, up, corner),
                    _ => throw new PdfFormatException("A stream uses a predictor that is not supported."),
                });
            }
        }

        return output;

        static int Paeth(int left, int up, int corner)
        {
            var estimate = left + up - corner;
            var (a, b, c) = (Math.Abs(estimate - left), Math.Abs(estimate - up), Math.Abs(estimate - corner));
            return a <= b && a <= c ? left : b <= c ? up : corner;
        }
    }

    private int LastIndexOf(ReadOnlySpan<byte> text) => _data.AsSpan().LastIndexOf(text);

    private PdfDictionary? ReadCrossReferences(int offset, HashSet<int> visited, bool earlier = true)
    {
        if (offset < 0 || offset >= _data.Length || !visited.Add(offset))
        {
            return null;
        }

        var lexer = new PdfLexer(_data, offset);
        lexer.SkipSpace();
        PdfDictionary trailer;
        if (_data.AsSpan(lexer.Position).StartsWith("xref"u8))
        {
            lexer.Position += 4;
            var table = new List<(int Number, Entry Entry)>();
            while (true)
            {
                lexer.SkipSpace();
                if (_data.AsSpan(lexer.Position).StartsWith("trailer"u8))
                {
                    lexer.Position += 7;
                    break;
                }

                if (lexer.Read(references: false) is not long first || lexer.Read(references: false) is not long count)
                {
                    throw new PdfFormatException("A cross-reference table is damaged.");
                }

                for (var index = 0; index < count; index++)
                {
                    var place = lexer.Read(references: false);
                    lexer.Read(references: false);
                    var kind = lexer.Read(references: false);
                    if (place is long at && kind is PdfLexer.Keyword { Text: "n" })
                    {
                        table.Add(((int)first + index, Entry.At((int)at)));
                    }
                    else if (kind is PdfLexer.Keyword { Text: "f" })
                    {
                        table.Add(((int)first + index, Entry.Free));
                    }
                }
            }

            trailer = lexer.Read() as PdfDictionary ?? throw new PdfFormatException("A cross-reference table has no trailer.");

            // In a hybrid file the table calls the objects of object streams free, and a stream named beside it
            // says where they really are: the stream belongs to the same revision and is heard first.
            if (trailer["XRefStm"] is long hybrid)
            {
                ReadCrossReferences((int)hybrid, visited, earlier: false);
            }

            foreach (var (number, entry) in table)
            {
                _entries.TryAdd(number, entry);
            }
        }
        else
        {
            var stream = ReadIndirect(offset, null) as PdfStream ?? throw new PdfFormatException("The cross-reference data is neither a table nor a stream.");
            trailer = stream.Dictionary;
            var bytes = Decode(stream) ?? throw new PdfFormatException("The cross-reference stream uses a filter that is not supported.");
            var widths = (Resolve(trailer["W"]) as List<object?> ?? []).Select(Whole).ToArray();
            if (widths.Length != 3 || widths.Any(width => width is < 0 or > 8))
            {
                throw new PdfFormatException("The cross-reference stream is damaged.");
            }

            var sections = Resolve(trailer["Index"]) is List<object?> index ? index.Select(Whole).ToArray() : [0, Whole(trailer["Size"])];
            var read = 0;
            for (var section = 0; section + 1 < sections.Length; section += 2)
            {
                for (var entry = 0; entry < sections[section + 1] && read + widths.Sum() <= bytes.Length; entry++)
                {
                    var type = widths[0] == 0 ? 1 : Field(widths[0]);
                    var second = Field(widths[1]);
                    var third = Field(widths[2]);
                    var number = sections[section] + entry;
                    _entries.TryAdd(number, type switch
                    {
                        1 => Entry.At((int)second),
                        2 => Entry.In((int)second, (int)third),
                        _ => Entry.Free,
                    });
                }
            }

            long Field(int width)
            {
                long value = 0;
                for (var index = 0; index < width; index++)
                {
                    value = (value << 8) | bytes[read++];
                }

                return value;
            }
        }

        if (earlier && trailer["Prev"] is long previous)
        {
            ReadCrossReferences((int)previous, visited);
        }

        return trailer;
    }

    private static int Whole(object? value) =>
        value is long whole and >= 0 and <= int.MaxValue ? (int)whole : throw new PdfFormatException("The cross-reference stream is damaged: a number is missing where one belongs.");

    private object? ReadIndirect(int offset, int? expected)
    {
        if (offset < 0 || offset >= _data.Length)
        {
            return null;
        }

        var lexer = new PdfLexer(_data, offset);
        if (lexer.Read(references: false) is not long number
            || lexer.Read(references: false) is not long
            || lexer.Read(references: false) is not PdfLexer.Keyword { Text: "obj" }
            || (expected is { } wanted && wanted != number))
        {
            throw new PdfFormatException($"No object starts at byte {offset}, where the cross-reference data says one does.");
        }

        var value = lexer.Read();
        if (value is not PdfDictionary dictionary)
        {
            return value;
        }

        lexer.SkipSpace();
        if (!_data.AsSpan(lexer.Position).StartsWith("stream"u8))
        {
            return value;
        }

        var start = lexer.Position + 6;
        if (start < _data.Length && _data[start] == 13)
        {
            start++;
        }

        if (start < _data.Length && _data[start] == 10)
        {
            start++;
        }

        var length = Resolve(dictionary["Length"]) is long given ? (int)given : -1;
        if (length < 0 || start + length > _data.Length || !FollowedByEnd(start + length))
        {
            var end = _data.AsSpan(start).IndexOf("endstream"u8);
            if (end < 0)
            {
                throw new PdfFormatException($"The stream of object {number} does not end.");
            }

            length = end;
            while (length > 0 && _data[start + length - 1] is 10 or 13)
            {
                length--;
            }
        }

        return new PdfStream(dictionary, start, length);

        bool FollowedByEnd(int at)
        {
            while (at < _data.Length && PdfLexer.IsSpace(_data[at]))
            {
                at++;
            }

            return _data.AsSpan(at).StartsWith("endstream"u8);
        }
    }

    private List<object?> Unpack(int number)
    {
        if (_unpacked.TryGetValue(number, out var known))
        {
            return known;
        }

        var objects = new List<object?>();
        _unpacked[number] = objects;
        if (Get(number) is PdfStream stream && Decode(stream) is { } bytes)
        {
            var count = stream.Dictionary["N"] is long n ? (int)n : 0;
            var first = stream.Dictionary["First"] is long f ? (int)f : 0;
            var header = new PdfLexer(bytes);
            var offsets = new List<int>();
            for (var index = 0; index < count; index++)
            {
                header.Read(references: false);
                offsets.Add(header.Read(references: false) is long at ? (int)at : 0);
            }

            foreach (var at in offsets)
            {
                objects.Add(new PdfLexer(bytes, first + at).Read());
            }
        }

        return objects;
    }

    /// <summary>A text string of the document (a name of a font, a title) as text.</summary>
    public static string Text(PdfString value) =>
        value.Bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(value.Bytes, 2, value.Bytes.Length - 2) : Encoding.Latin1.GetString(value.Bytes);
}
