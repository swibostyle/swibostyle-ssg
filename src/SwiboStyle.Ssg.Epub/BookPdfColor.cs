using System.Globalization;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// A colour as a press prints it, to take the place of an RGB colour of the PDF: a mix of the four process inks,
/// one spot ink, or the registration colour that prints on every plate.
/// </summary>
public sealed record BookPdfColor
{
    private BookPdfColor(string? spot, double cyan, double magenta, double yellow, double black)
    {
        foreach (var (value, name) in (ReadOnlySpan<(double, string)>)[(cyan, nameof(cyan)), (magenta, nameof(magenta)), (yellow, nameof(yellow)), (black, nameof(black))])
        {
            if (value is not (>= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(name, value, "The amount of an ink goes from 0 (none) to 1 (full).");
            }
        }

        (Spot, Cyan, Magenta, Yellow, Black) = (spot, cyan, magenta, yellow, black);
    }

    /// <summary>The registration colour: it prints at full strength on every plate. For crop marks and register marks.</summary>
    public static BookPdfColor Registration { get; } = new("All", 1, 1, 1, 1);

    /// <summary>Black ink only, for text.</summary>
    public static BookPdfColor BlackOnly { get; } = new(null, 0, 0, 0, 1);

    /// <summary>The name of the spot ink; <c>All</c> for the registration colour; null for process inks.</summary>
    public string? Spot { get; }

    /// <summary>The amount of cyan, from 0 to 1. For a spot ink, of the mix that stands in for it on a proof.</summary>
    public double Cyan { get; }

    /// <summary>The amount of magenta.</summary>
    public double Magenta { get; }

    /// <summary>The amount of yellow.</summary>
    public double Yellow { get; }

    /// <summary>The amount of black.</summary>
    public double Black { get; }

    /// <summary>A mix of the four process inks, each from 0 to 1.</summary>
    public static BookPdfColor Cmyk(double cyan, double magenta, double yellow, double black) => new(null, cyan, magenta, yellow, black);

    /// <summary>
    /// One spot ink at full strength. The four amounts are the process mix a proof or a screen shows in its place.
    /// </summary>
    public static BookPdfColor SpotInk(string name, double cyan, double magenta, double yellow, double black) =>
        string.IsNullOrWhiteSpace(name) || name is "All" or "None"
            ? throw new ArgumentException("A spot ink needs a name of its own; 'All' and 'None' have a meaning in PDF.", nameof(name))
            : new(name, cyan, magenta, yellow, black);

    /// <summary>The key of an RGB colour in the table of replacements: <c>#rrggbb</c>, lower case.</summary>
    internal static string Key(string rgb)
    {
        var text = rgb.Trim().TrimStart('#');
        if (text.Length == 3)
        {
            text = string.Concat(text.Select(digit => $"{digit}{digit}"));
        }

        return text.Length == 6 && int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)
            ? "#" + text.ToLowerInvariant()
            : throw new ArgumentException($"'{rgb}' is not an RGB colour. Write it as #rrggbb.", nameof(rgb));
    }
}
