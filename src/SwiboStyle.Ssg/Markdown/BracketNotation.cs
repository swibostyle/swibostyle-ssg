using System.Text;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax.Inlines;

namespace SwiboStyle.Ssg.Markdown;

/// <summary>A base text with its reading, written as <c>｜base《reading》</c>.</summary>
internal sealed class RubyInline(string baseText, string reading) : LeafInline
{
    /// <summary>The text the reading belongs to.</summary>
    public string BaseText { get; } = baseText;

    /// <summary>The reading shown beside the base text.</summary>
    public string Reading { get; } = reading;
}

/// <summary>
/// Adds the ruby and emphasis notations of <see cref="MarkdownOptions"/> to a Markdown pipeline.
/// They are read as inline elements, so code spans and code blocks keep their text.
/// </summary>
internal sealed class BracketNotation(MarkdownOptions options) : IMarkdownExtension
{
    /// <inheritdoc />
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.InlineParsers.Contains<Parser>())
        {
            // Before the table parser, which would otherwise take the half-width bar of a ruby.
            pipeline.InlineParsers.Insert(0, new Parser(options));
        }
    }

    /// <inheritdoc />
    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer html && !html.ObjectRenderers.Contains<RubyRenderer>())
        {
            html.ObjectRenderers.Add(new RubyRenderer());
        }
    }

    private sealed class RubyRenderer : HtmlObjectRenderer<RubyInline>
    {
        protected override void Write(HtmlRenderer renderer, RubyInline ruby)
        {
            if (!renderer.EnableHtmlForInline)
            {
                renderer.WriteEscape(ruby.BaseText);
                return;
            }

            renderer.Write("<ruby>").WriteEscape(ruby.BaseText);
            renderer.Write("<rp>（</rp><rt>").WriteEscape(ruby.Reading);
            renderer.Write("</rt><rp>）</rp></ruby>");
        }
    }

    private sealed class Parser : InlineParser
    {
        private const char Open = '《';
        private const char Close = '》';
        private const char WideBar = '｜';
        private const char NarrowBar = '|';
        private const int LongestBase = 20;
        private const int LongestReading = 50;

        private readonly MarkdownOptions _options;

        public Parser(MarkdownOptions options)
        {
            _options = options;
            OpeningCharacters = options.Ruby ? [Open, WideBar, NarrowBar] : [Open];
        }

        public override bool Match(InlineProcessor processor, ref StringSlice slice)
        {
            var text = slice.Text;
            var start = slice.Start;
            var end = slice.End;
            if (text[start] != Open)
            {
                return MatchBar(processor, ref slice, text, start, end);
            }

            if (start + 1 <= end && text[start + 1] == Open)
            {
                return _options.DoubleBracketEmphasis && MatchEmphasis(processor, ref slice, text, start, end);
            }

            if (!_options.Ruby
                || processor.Inline is not LiteralInline before
                || ReadingEnd(text, start, end) is not { } close)
            {
                return false;
            }

            var content = before.Content;
            var baseLength = TrailingKanji(content);
            if (baseLength == 0)
            {
                return false;
            }

            var baseText = content.Text.Substring(content.End - baseLength + 1, baseLength);
            if (baseLength == content.Length)
            {
                before.Remove();
            }
            else
            {
                content.End -= baseLength;
                before.Content = content;
            }

            processor.Inline = Placed(new RubyInline(baseText, text.Substring(start + 1, close - start - 1)), processor, start - baseLength, close);
            slice.Start = close + 1;
            return true;
        }

        /// <summary>Says where in the source a ruby is written, so that a check can point at it.</summary>
        private static RubyInline Placed(RubyInline ruby, InlineProcessor processor, int start, int end)
        {
            var position = processor.GetSourcePosition(start, out var line, out var column);
            ruby.Span = new(position, position + end - start);
            ruby.Line = line;
            ruby.Column = column;
            return ruby;
        }

        private static bool MatchBar(InlineProcessor processor, ref StringSlice slice, string text, int start, int end)
        {
            if (start + 1 <= end && text[start + 1] == Open)
            {
                processor.Inline = new LiteralInline(Open.ToString());
                slice.Start = start + 2;
                return true;
            }

            var open = -1;
            for (var index = start + 1; index <= end && index - start - 1 <= LongestBase; index++)
            {
                var character = text[index];
                if (character == Open)
                {
                    open = index;
                    break;
                }

                if (character is WideBar or NarrowBar or Close or '\n' or '\r')
                {
                    return false;
                }
            }

            if (open <= start + 1 || ReadingEnd(text, open, end) is not { } close)
            {
                return false;
            }

            var baseText = text.Substring(start + 1, open - start - 1);
            if (text[start] == NarrowBar && (char.IsWhiteSpace(baseText[0]) || char.IsWhiteSpace(baseText[^1])))
            {
                // A cell of a table, not a ruby.
                return false;
            }

            processor.Inline = Placed(new RubyInline(baseText, text.Substring(open + 1, close - open - 1)), processor, start, close);
            slice.Start = close + 1;
            return true;
        }

        private static bool MatchEmphasis(InlineProcessor processor, ref StringSlice slice, string text, int start, int end)
        {
            for (var index = start + 2; index < end; index++)
            {
                var character = text[index];
                if (character is Open or '\n' or '\r')
                {
                    return false;
                }

                if (character == Close)
                {
                    if (index == start + 2 || text[index + 1] != Close)
                    {
                        return false;
                    }

                    var emphasis = new EmphasisInline { DelimiterChar = '*', DelimiterCount = 2, IsClosed = true };
                    emphasis.AppendChild(new LiteralInline(text.Substring(start + 2, index - start - 2)));
                    processor.Inline = emphasis;
                    slice.Start = index + 2;
                    return true;
                }
            }

            return false;
        }

        /// <summary>The position of the <c>》</c> that closes the reading opened at <paramref name="open"/>, if it is a reading.</summary>
        private static int? ReadingEnd(string text, int open, int end)
        {
            for (var index = open + 1; index <= end && index - open - 1 <= LongestReading; index++)
            {
                var character = text[index];
                if (character == Close)
                {
                    return index == open + 1 ? null : index;
                }

                if (character is Open or '\n' or '\r')
                {
                    return null;
                }
            }

            return null;
        }

        /// <summary>
        /// The number of characters at the end of <paramref name="content"/> that are kanji,
        /// or zero when there are more of them than a base may have.
        /// </summary>
        private static int TrailingKanji(StringSlice content)
        {
            var text = content.Text;
            var length = 0;
            var index = content.End;
            while (index >= content.Start)
            {
                var width = char.IsLowSurrogate(text[index]) && index > content.Start ? 2 : 1;
                if (!Rune.TryGetRuneAt(text, index - width + 1, out var rune) || !IsKanji(rune.Value))
                {
                    break;
                }

                length += width;
                index -= width;
                if (length > LongestBase)
                {
                    return 0;
                }
            }

            return length;
        }

        private static bool IsKanji(int codePoint)
            => codePoint is (>= 0x3400 and <= 0x4DBF)
                or (>= 0x4E00 and <= 0x9FFF)
                or (>= 0xF900 and <= 0xFAFF)
                or (>= 0x20000 and <= 0x323AF)
                or 0x3005 or 0x3006 or 0x3007 or 0x30F6;
    }
}
