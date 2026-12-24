using System.Globalization;

namespace SwiboStyle.Ssg.Epub.Pdf;

/// <summary>
/// Goes through everything a PDF draws with (page contents, forms, tiling patterns, the glyphs of Type 3 fonts),
/// notes the RGB colours that fills and strokes are set to, and, given a table, replaces them with print colours.
/// </summary>
internal sealed class PdfInks
{
    private readonly PdfDocument _document;
    private readonly PdfUpdate? _update;
    private readonly IReadOnlyDictionary<string, BookPdfColor> _table;
    private readonly Dictionary<int, (PdfDictionary Dictionary, byte[] Content)> _streams = [];
    private readonly Dictionary<int, HashSet<string>> _streamNeeds = [];
    private readonly Dictionary<BookPdfColor, (string Name, PdfReference Space)> _spaces = [];
    private readonly HashSet<int> _visited = [];
    private readonly Dictionary<int, List<string>> _colors = [];
    private int _page;

    private PdfInks(PdfDocument document, PdfUpdate? update, IReadOnlyDictionary<string, BookPdfColor> table)
    {
        _document = document;
        _update = update;
        _table = table;
    }

    /// <summary>The RGB colours that are left as they are, each with the pages that use it, in order of first use.</summary>
    public List<(string Color, SortedSet<int> Pages)> Remaining { get; } = [];

    /// <summary>How many operators were replaced.</summary>
    public int Replaced { get; private set; }

    /// <summary>Looks at the colours, and replaces those of the table when an update is given to take the changes.</summary>
    public static PdfInks Run(PdfDocument document, PdfUpdate? update = null, IReadOnlyDictionary<string, BookPdfColor>? table = null)
    {
        var inks = new PdfInks(document, update, table ?? new Dictionary<string, BookPdfColor>());
        foreach (var (page, reference, inherited) in document.Pages())
        {
            inks._page++;
            var needs = new HashSet<string>();
            foreach (var content in document.Resolve(page["Contents"]) is List<object?> many ? many : [page["Contents"]])
            {
                if (content is PdfReference stream)
                {
                    needs.UnionWith(inks.Stream(stream.Number));
                }
            }

            var own = page.Contains("Resources");
            needs.UnionWith(inks.Resources(document.Dictionary(own ? page["Resources"] : inherited["Resources"])));
            if (needs.Count > 0)
            {
                inks.Define(update!.Edit(reference.Number, page), own ? page["Resources"] : inherited["Resources"], needs);
            }
        }

        if (update is not null)
        {
            foreach (var (number, (dictionary, content)) in inks._streams)
            {
                update.Replace(number, dictionary, content);
            }
        }

        return inks;
    }

    /// <summary>Handles one content stream and returns the names of the colour spaces its new content uses.</summary>
    private HashSet<string> Stream(int number)
    {
        if (_streamNeeds.TryGetValue(number, out var known))
        {
            Note(number);
            return known;
        }

        var needs = _streamNeeds[number] = [];
        if (_document.Get(number) is not PdfStream stream || _document.Decode(stream) is not { } content)
        {
            return needs;
        }

        var operators = PdfContent.RgbOperators(content);
        _colors[number] = [.. operators.Where(one => !_table.ContainsKey(one.Color)).Select(one => one.Color).Distinct()];
        Note(number);
        if (_update is null || !operators.Any(one => _table.ContainsKey(one.Color)))
        {
            return needs;
        }

        var rewritten = PdfContent.Replace(content, operators, one =>
        {
            if (!_table.TryGetValue(one.Color, out var ink))
            {
                return null;
            }

            Replaced++;
            if (ink.Spot is null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{PdfUpdate.Number(ink.Cyan)} {PdfUpdate.Number(ink.Magenta)} {PdfUpdate.Number(ink.Yellow)} {PdfUpdate.Number(ink.Black)} {(one.Stroke ? "K" : "k")}");
            }

            var name = Space(ink);
            needs.Add(name);
            return one.Stroke ? $"/{name} CS 1 SCN" : $"/{name} cs 1 scn";
        });
        _streams[number] = (stream.Dictionary.Clone(), rewritten);
        return needs;
    }

    /// <summary>Counts the colours a stream leaves as RGB for the page that is being looked at.</summary>
    private void Note(int number)
    {
        foreach (var color in _colors.GetValueOrDefault(number) ?? [])
        {
            var entry = Remaining.FirstOrDefault(one => one.Color == color);
            if (entry.Pages is null)
            {
                Remaining.Add(entry = (color, []));
            }

            entry.Pages.Add(_page);
        }
    }

    /// <summary>
    /// Handles what a resource dictionary names that has content of its own. Returns the colour spaces that
    /// content without resources of its own needs from the dictionary it was reached through.
    /// </summary>
    private HashSet<string> Resources(PdfDictionary? resources, int depth = 0)
    {
        var passedUp = new HashSet<string>();
        if (resources is null || depth > 16)
        {
            return passedUp;
        }

        foreach (var kind in (string[])["XObject", "Pattern"])
        {
            if (_document.Dictionary(resources[kind]) is not { } entries)
            {
                continue;
            }

            foreach (var key in entries.Keys)
            {
                if (entries[key] is PdfReference reference
                    && _document.Get(reference.Number) is PdfStream stream
                    && (stream.Dictionary.IsName("Subtype", "Form") || stream.Dictionary["PatternType"] is 1L))
                {
                    passedUp.UnionWith(Holder(reference.Number, stream.Dictionary, [reference.Number], depth));
                }
            }
        }

        if (_document.Dictionary(resources["Font"]) is { } fonts)
        {
            foreach (var key in fonts.Keys)
            {
                if (fonts[key] is PdfReference reference
                    && _document.Get(reference.Number) is PdfDictionary font
                    && font.IsName("Subtype", "Type3")
                    && _document.Dictionary(font["CharProcs"]) is { } glyphs)
                {
                    var streams = glyphs.Keys.Select(glyph => glyphs[glyph]).OfType<PdfReference>().Select(glyph => glyph.Number).ToList();
                    passedUp.UnionWith(Holder(reference.Number, font, streams, depth));
                }
            }
        }

        return passedUp;
    }

    /// <summary>A form, a pattern or a Type 3 font: its content streams, and the resources they use.</summary>
    private HashSet<string> Holder(int number, PdfDictionary holder, List<int> streams, int depth)
    {
        var first = _visited.Add(number);
        var needs = new HashSet<string>();
        foreach (var stream in streams)
        {
            needs.UnionWith(Stream(stream));
        }

        if (!first)
        {
            return holder.Contains("Resources") ? [] : needs;
        }

        needs.UnionWith(Resources(_document.Dictionary(holder["Resources"]), depth + 1));
        if (needs.Count == 0 || !holder.Contains("Resources"))
        {
            return needs;
        }

        if (_document.Get(number) is PdfStream self)
        {
            if (!_streams.TryGetValue(number, out var changed))
            {
                changed = (self.Dictionary.Clone(), _document.Decode(self)!);
            }

            Define(changed.Dictionary, holder["Resources"], needs);
            _streams[number] = changed;
        }
        else
        {
            Define(_update!.Edit(number, holder), holder["Resources"], needs);
        }

        return [];
    }

    /// <summary>Adds the colour spaces to the resources an owner uses, in the copies that are written.</summary>
    private void Define(PdfDictionary owner, object? resources, HashSet<string> names)
    {
        PdfDictionary target;
        if (resources is PdfReference shared && _document.Get(shared.Number) is PdfDictionary original)
        {
            target = _update!.Edit(shared.Number, original);
        }
        else
        {
            target = owner["Resources"] is PdfDictionary own && !ReferenceEquals(own, resources) ? own : (_document.Dictionary(resources) ?? new PdfDictionary()).Clone();
            owner["Resources"] = target;
        }

        var spaces = (_document.Dictionary(target["ColorSpace"]) ?? new PdfDictionary()).Clone();
        foreach (var (name, space) in _spaces.Values)
        {
            if (names.Contains(name))
            {
                spaces[name] = space;
            }
        }

        target["ColorSpace"] = spaces;
    }

    /// <summary>
    /// The name of the colour space of a spot ink, made the first time the ink is used. The name carries the number
    /// of the new object, so it cannot be one that an earlier change of the same file gave out.
    /// </summary>
    private string Space(BookPdfColor ink)
    {
        if (!_spaces.TryGetValue(ink, out var space))
        {
            var tint = new PdfDictionary();
            tint["FunctionType"] = 2L;
            tint["Domain"] = new List<object?> { 0L, 1L };
            tint["C0"] = new List<object?> { 0L, 0L, 0L, 0L };
            tint["C1"] = new List<object?> { ink.Cyan, ink.Magenta, ink.Yellow, ink.Black };
            tint["N"] = 1L;
            var array = new List<object?> { new PdfName("Separation"), new PdfName(ink.Spot!), new PdfName("DeviceCMYK"), tint };
            var added = _update!.Add(array);
            space = _spaces[ink] = (string.Create(CultureInfo.InvariantCulture, $"SwiboInk{added.Number}"), added);
        }

        return space.Name;
    }
}
