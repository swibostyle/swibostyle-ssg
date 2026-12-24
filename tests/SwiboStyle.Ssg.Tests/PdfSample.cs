using System.Globalization;
using System.Text;

namespace SwiboStyle.Ssg.Tests;

/// <summary>Writes small PDF files for tests: numbered objects, with a cross-reference table or packed into an object stream.</summary>
internal sealed class PdfSample
{
    private readonly List<(string Body, byte[]? Stream)> _objects = [];

    /// <summary>Adds an object and returns its number.</summary>
    public int Add(string body, string? stream = null)
    {
        _objects.Add((body, stream is null ? null : Encoding.Latin1.GetBytes(stream)));
        return _objects.Count;
    }

    /// <summary>A document of pages that each have a content stream and the given resources.</summary>
    public static PdfSample WithPages(string resources, params string[] contents)
    {
        var sample = new PdfSample();
        var count = contents.Length;
        sample.Add("<< /Type /Catalog /Pages 2 0 R >>");
        sample.Add($"<< /Type /Pages /Count {count} /Kids [{string.Join(' ', Enumerable.Range(0, count).Select(index => $"{3 + (2 * index)} 0 R"))}] /MediaBox [0 0 200 300] /Resources {resources} >>");
        foreach (var content in contents)
        {
            var page = sample.Add("");
            sample._objects[page - 1] = ($"<< /Type /Page /Parent 2 0 R /Contents {page + 1} 0 R >>", null);
            sample.Add($"<< /Length {content.Length} >>", content);
        }

        return sample;
    }

    /// <summary>
    /// The text that was added to a file after its first <paramref name="originalLength"/> bytes, with the
    /// compressed streams of that part opened: what an update wrote, readable.
    /// </summary>
    public static string Added(byte[] file, int originalLength)
    {
        var text = new StringBuilder();
        var at = originalLength;
        while (true)
        {
            var start = file.AsSpan(at).IndexOf("\nstream\n"u8);
            if (start < 0)
            {
                break;
            }

            var data = at + start + 8;
            var length = file.AsSpan(data).IndexOf("\nendstream"u8);
            text.Append(Encoding.Latin1.GetString(file, at, start)).Append("\nstream\n");
            try
            {
                using var inflater = new System.IO.Compression.ZLibStream(new MemoryStream(file, data, length), System.IO.Compression.CompressionMode.Decompress);
                using var plain = new MemoryStream();
                inflater.CopyTo(plain);
                text.Append(Encoding.Latin1.GetString(plain.ToArray()));
            }
            catch (InvalidDataException)
            {
                text.Append("(binary)");
            }

            at = data + length;
        }

        return text.Append(Encoding.Latin1.GetString(file, at, file.Length - at)).ToString();
    }

    public byte[] ToBytes(bool packed = false)
    {
        var file = new MemoryStream();
        Write(file, "%PDF-1.7\n");
        var offsets = new long[_objects.Count + 3];
        var inStream = new Dictionary<int, int>();
        var streamNumber = _objects.Count + 1;
        if (packed)
        {
            var plain = Enumerable.Range(1, _objects.Count).Where(number => _objects[number - 1].Stream is null).ToList();
            var bodies = new StringBuilder();
            var header = new StringBuilder();
            foreach (var number in plain)
            {
                inStream[number] = inStream.Count;
                header.Append(CultureInfo.InvariantCulture, $"{number} {bodies.Length} ");
                bodies.Append(_objects[number - 1].Body).Append('\n');
            }

            offsets[streamNumber] = file.Position;
            var content = header.ToString() + bodies;
            Write(file, $"{streamNumber} 0 obj\n<< /Type /ObjStm /N {plain.Count} /First {header.Length} /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");
        }

        for (var number = 1; number <= _objects.Count; number++)
        {
            if (inStream.ContainsKey(number))
            {
                continue;
            }

            var (body, stream) = _objects[number - 1];
            offsets[number] = file.Position;
            Write(file, $"{number} 0 obj\n{body}\n");
            if (stream is not null)
            {
                Write(file, "stream\n");
                file.Write(stream);
                Write(file, "\nendstream\n");
            }

            Write(file, "endobj\n");
        }

        var start = file.Position;
        if (packed)
        {
            var xrefNumber = streamNumber + 1;
            var entries = new MemoryStream();
            for (var number = 0; number <= xrefNumber; number++)
            {
                var (type, second, third) = number == 0 ? (0, 0L, 255)
                    : inStream.TryGetValue(number, out var index) ? (2, streamNumber, index)
                    : (1, number == xrefNumber ? start : offsets[number], 0);
                entries.Write([(byte)type, (byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)third]);
            }

            Write(file, $"{xrefNumber} 0 obj\n<< /Type /XRef /Size {xrefNumber + 1} /W [1 4 1] /Root 1 0 R /Length {entries.Length} >>\nstream\n");
            entries.WriteTo(file);
            Write(file, "\nendstream\nendobj\n");
        }
        else
        {
            Write(file, $"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");
            for (var number = 1; number <= _objects.Count; number++)
            {
                Write(file, $"{offsets[number]:D10} 00000 n \n");
            }

            Write(file, $"trailer\n<< /Size {_objects.Count + 1} /Root 1 0 R >>\n");
        }

        Write(file, $"startxref\n{start}\n%%EOF\n");
        return file.ToArray();

        static void Write(Stream target, string text) => target.Write(Encoding.Latin1.GetBytes(text));
    }
}
