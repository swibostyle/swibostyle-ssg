using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace SwiboStyle.Ssg.Epub.Pdf;

/// <summary>
/// Changes to a PDF that are written after its last byte, as the format provides for: objects that replace
/// earlier ones and new objects, followed by cross-reference data that points back to what was there.
/// Nothing of the original file is touched, and a reader that ignores the addition still sees the original.
/// </summary>
internal sealed class PdfUpdate(PdfDocument document)
{
    private readonly SortedDictionary<int, byte[]> _objects = [];
    private readonly Dictionary<int, PdfDictionary> _edited = [];
    private int _next = document.Size;

    /// <summary>Whether anything was replaced or added.</summary>
    public bool HasChanges => _objects.Count > 0 || _edited.Count > 0;

    /// <summary>
    /// The copy of a dictionary object that takes changes and is written in its place; the same copy each time,
    /// so that changes made for different reasons end up in one object.
    /// </summary>
    public PdfDictionary Edit(int number, PdfDictionary original) =>
        _edited.TryGetValue(number, out var copy) ? copy : _edited[number] = original.Clone();

    /// <summary>Puts an object in the place of the one with this number.</summary>
    public void Replace(int number, object? value) => _objects[number] = Serialize(value);

    /// <summary>Puts a stream with new content in the place of the one with this number. The content is compressed.</summary>
    public void Replace(int number, PdfDictionary dictionary, byte[] content) => _objects[number] = StreamBytes(dictionary, content);

    /// <summary>Adds an object and returns the reference to it.</summary>
    public PdfReference Add(object? value)
    {
        var number = _next++;
        _objects[number] = Serialize(value);
        return new(number, 0);
    }

    /// <summary>Writes the original file and the changes.</summary>
    public void Save(string file)
    {
        using var output = File.Create(file);
        output.Write(document.Data);
        if (!HasChanges)
        {
            return;
        }

        if (document.Data[^1] is not (10 or 13))
        {
            output.WriteByte(10);
        }

        foreach (var (number, dictionary) in _edited)
        {
            _objects.TryAdd(number, Serialize(dictionary));
        }

        var offsets = new SortedDictionary<int, long>();
        foreach (var (number, body) in _objects)
        {
            offsets[number] = output.Position;
            Write(output, string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n"));
            output.Write(body);
            Write(output, "\nendobj\n");
        }

        var trailer = new PdfDictionary();
        foreach (var key in (string[])["Root", "Info", "ID"])
        {
            if (document.Trailer.Contains(key))
            {
                trailer[key] = document.Trailer[key];
            }
        }

        trailer["Prev"] = (long)document.StartXref;
        var start = output.Position;
        if (document.Trailer.IsName("Type", "XRef"))
        {
            var number = _next++;
            offsets[number] = start;
            trailer["Type"] = new PdfName("XRef");
            trailer["Size"] = (long)_next;
            trailer["W"] = new List<object?> { 1L, 8L, 2L };
            trailer["Index"] = Runs(offsets.Keys).SelectMany(run => new object?[] { (long)run.First, (long)run.Count }).ToList();
            var entries = new MemoryStream();
            Span<byte> entry = stackalloc byte[11];
            foreach (var offset in offsets.Values)
            {
                entry.Clear();
                entry[0] = 1;
                System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(entry[1..], offset);
                entries.Write(entry);
            }

            trailer["Length"] = entries.Length;
            Write(output, string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n"));
            output.Write(Serialize(trailer));
            Write(output, "\nstream\n");
            entries.WriteTo(output);
            Write(output, "\nendstream\nendobj\n");
        }
        else
        {
            trailer["Size"] = (long)_next;
            Write(output, "xref\n");
            foreach (var (first, count) in Runs(offsets.Keys))
            {
                Write(output, string.Create(CultureInfo.InvariantCulture, $"{first} {count}\n"));
                for (var number = first; number < first + count; number++)
                {
                    Write(output, string.Create(CultureInfo.InvariantCulture, $"{offsets[number]:D10} 00000 n \n"));
                }
            }

            Write(output, "trailer\n");
            output.Write(Serialize(trailer));
            output.WriteByte(10);
        }

        Write(output, string.Create(CultureInfo.InvariantCulture, $"startxref\n{start}\n%%EOF\n"));
    }

    private static IEnumerable<(int First, int Count)> Runs(IEnumerable<int> numbers)
    {
        int? first = null;
        var count = 0;
        foreach (var number in numbers)
        {
            if (first is { } start && number == start + count)
            {
                count++;
                continue;
            }

            if (first is { } done)
            {
                yield return (done, count);
            }

            first = number;
            count = 1;
        }

        if (first is { } last)
        {
            yield return (last, count);
        }
    }

    private static byte[] StreamBytes(PdfDictionary dictionary, byte[] content)
    {
        using var packed = new MemoryStream();
        using (var deflater = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflater.Write(content);
        }

        var header = dictionary.Clone();
        header.Remove("DecodeParms");
        header["Filter"] = new PdfName("FlateDecode");
        header["Length"] = packed.Length;
        using var output = new MemoryStream();
        output.Write(Serialize(header));
        Write(output, "\nstream\n");
        packed.WriteTo(output);
        Write(output, "\nendstream");
        return output.ToArray();
    }

    private static void Write(Stream output, string text) => output.Write(Encoding.ASCII.GetBytes(text));

    /// <summary>An object as the bytes that stand for it in a file.</summary>
    public static byte[] Serialize(object? value)
    {
        var text = new StringBuilder();
        Append(text, value);
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>A number as a content stream or an object writes it: no exponent, no trailing zeros.</summary>
    public static string Number(double value) =>
        Math.Round(value, 5).ToString("0.#####", CultureInfo.InvariantCulture);

    private static void Append(StringBuilder text, object? value)
    {
        switch (value)
        {
            case null: text.Append("null"); break;
            case bool flag: text.Append(flag ? "true" : "false"); break;
            case long whole: text.Append(whole.ToString(CultureInfo.InvariantCulture)); break;
            case int whole: text.Append(whole.ToString(CultureInfo.InvariantCulture)); break;
            case double real: text.Append(Number(real)); break;
            case PdfReference reference: text.Append(CultureInfo.InvariantCulture, $"{reference.Number} {reference.Generation} R"); break;
            case PdfName name:
                text.Append('/');
                foreach (var one in Encoding.UTF8.GetBytes(name.Value))
                {
                    if (one is <= 32 or >= 127 or (byte)'#' || PdfLexer.IsDelimiter(one))
                    {
                        text.Append(CultureInfo.InvariantCulture, $"#{one:X2}");
                    }
                    else
                    {
                        text.Append((char)one);
                    }
                }

                break;
            case PdfString bytes:
                text.Append('<').Append(Convert.ToHexString(bytes.Bytes)).Append('>');
                break;
            case List<object?> array:
                text.Append('[');
                for (var index = 0; index < array.Count; index++)
                {
                    if (index > 0)
                    {
                        text.Append(' ');
                    }

                    Append(text, array[index]);
                }

                text.Append(']');
                break;
            case PdfDictionary dictionary:
                text.Append("<<");
                foreach (var key in dictionary.Keys)
                {
                    Append(text, new PdfName(key));
                    text.Append(' ');
                    Append(text, dictionary[key]);
                    text.Append(' ');
                }

                text.Append(">>");
                break;
            default:
                throw new InvalidOperationException($"A {value.GetType().Name} cannot be written into a PDF.");
        }
    }
}
