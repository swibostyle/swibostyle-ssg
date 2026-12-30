using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Replaces runs of text in the pages of one book with images, drawing each different run once.
/// </summary>
internal sealed class TextImageSet(ITextImages source, string directory)
{
    private static readonly HashSet<string> SkippedElements = new(StringComparer.Ordinal) { "title", "script", "style" };

    private readonly Dictionary<string, (string File, string Class, string Alt)> _images = new(StringComparer.Ordinal);
    private readonly List<(string File, byte[] Png)> _files = [];

    /// <summary>The images drawn so far, by their file in the site, in the order they were first needed.</summary>
    public IReadOnlyList<(string File, byte[] Png)> Files => _files;

    /// <summary>Replaces the runs in the text of <paramref name="root"/>, which is already in the XHTML namespace.</summary>
    /// <param name="root">The <c>html</c> element of a page.</param>
    /// <param name="reference">Gives the reference from the page to a file of the site.</param>
    public void Replace(XElement root, Func<string, string> reference)
    {
        var texts = root.DescendantNodes().OfType<XText>()
            .Where(text => text.Ancestors().All(element =>
                element.Name.Namespace == XhtmlDocument.Xhtml && !SkippedElements.Contains(element.Name.LocalName)))
            .ToList();
        foreach (var text in texts)
        {
            var value = text.Value;
            var runs = source.Find(value);
            if (runs.Count == 0)
            {
                continue;
            }

            var replacement = new List<XNode>();
            var position = 0;
            foreach (var run in runs)
            {
                if (run.Start < position || run.Length <= 0 || run.Start + run.Length > value.Length)
                {
                    throw new InvalidOperationException("The runs of text to show as images overlap, or reach outside the text.");
                }

                if (run.Start > position)
                {
                    replacement.Add(new XText(value[position..run.Start]));
                }

                var characters = value.Substring(run.Start, run.Length);
                var (file, @class, alt) = ImageOf(characters);
                replacement.Add(new XElement(
                    XhtmlDocument.Xhtml + "img",
                    new XAttribute("class", @class),
                    new XAttribute("src", reference(file)),
                    new XAttribute("alt", alt)));
                position = run.Start + run.Length;
            }

            if (position < value.Length)
            {
                replacement.Add(new XText(value[position..]));
            }

            text.ReplaceWith(replacement);
        }
    }

    private (string File, string Class, string Alt) ImageOf(string characters)
    {
        if (!_images.TryGetValue(characters, out var image))
        {
            var drawn = source.Draw(characters);
            image = (directory + FileName(characters), drawn.Class, drawn.Alt ?? characters);
            _images.Add(characters, image);
            _files.Add((image.File, drawn.Png));
        }

        return image;
    }

    /// <summary>The code points of the run in hexadecimal, so that the same run has the same file in every build.</summary>
    private static string FileName(string characters)
    {
        var name = new StringBuilder();
        foreach (var rune in characters.EnumerateRunes())
        {
            name.Append(name.Length == 0 ? "" : "-").Append(rune.Value.ToString("x4", CultureInfo.InvariantCulture));
        }

        return name.Append(".png").ToString();
    }
}
