using System.Diagnostics.CodeAnalysis;

namespace SwiboStyle.Ssg.Epub.Pdf;

/// <summary>A name object, without its slash.</summary>
internal sealed record PdfName(string Value);

/// <summary>A string object, as its bytes.</summary>
internal sealed record PdfString(byte[] Bytes);

/// <summary>A reference to an indirect object.</summary>
internal readonly record struct PdfReference(int Number, int Generation);

/// <summary>A dictionary. The order of the keys is kept, so that a rewritten object reads like the one it replaces.</summary>
internal sealed class PdfDictionary
{
    private readonly List<string> _keys = [];
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Keys => _keys;

    public object? this[string key]
    {
        get => _values.GetValueOrDefault(key);
        set
        {
            if (!_values.ContainsKey(key))
            {
                _keys.Add(key);
            }

            _values[key] = value;
        }
    }

    public bool Contains(string key) => _values.ContainsKey(key);

    public void Remove(string key)
    {
        if (_values.Remove(key))
        {
            _keys.Remove(key);
        }
    }

    public PdfDictionary Clone()
    {
        var copy = new PdfDictionary();
        foreach (var key in _keys)
        {
            copy[key] = _values[key];
        }

        return copy;
    }

    public bool IsName(string key, string value) => _values.GetValueOrDefault(key) is PdfName name && name.Value == value;

    public bool TryGetName(string key, [NotNullWhen(true)] out string? value)
    {
        value = (_values.GetValueOrDefault(key) as PdfName)?.Value;
        return value is not null;
    }
}

/// <summary>A stream object: its dictionary and where its bytes are in the file.</summary>
internal sealed record PdfStream(PdfDictionary Dictionary, int Start, int Length);

/// <summary>The file is not a PDF this library can read.</summary>
internal sealed class PdfFormatException(string message) : Exception(message);
