using System.Text;
using System.Text.RegularExpressions;

namespace SwiboStyle.Ssg;

/// <summary>
/// The files of a directory that <see cref="StaticSite.MapFiles"/> mapped, to say
/// more about: which of them are meant, and which targets they are for. A pattern is matched against the path of a
/// file relative to the directory, with <c>/</c> separators: <c>*</c> stands for any characters within a name,
/// <c>?</c> for one, and <c>**</c> for any number of directories, as in <c>**/*.ttf</c> or <c>fonts/**</c>.
/// Letters are compared as they are written.
/// </summary>
public sealed class SiteFiles
{
    private readonly List<Regex> _only = [];
    private readonly List<Regex> _without = [];
    private readonly List<string> _includeIf = [];
    private readonly List<string> _excludeIf = [];

    internal SiteFiles()
    {
    }

    internal bool NamesFiles => _only.Count > 0;

    internal IReadOnlyCollection<string> IncludedFor => _includeIf;

    internal IReadOnlyCollection<string> ExcludedFor => _excludeIf;

    /// <summary>
    /// Leaves out the files that match none of these patterns. A mapping that names its files this way decides about
    /// them over a mapping of the whole directory; two that name the same file stop the build.
    /// </summary>
    /// <exception cref="ArgumentException">A pattern is empty.</exception>
    public SiteFiles Include(params string[] patterns)
    {
        _only.AddRange(patterns.Select(Pattern));
        return this;
    }

    /// <summary>Leaves out the files that match one of these patterns.</summary>
    /// <exception cref="ArgumentException">A pattern is empty.</exception>
    public SiteFiles Exclude(params string[] patterns)
    {
        _without.AddRange(patterns.Select(Pattern));
        return this;
    }

    /// <summary>
    /// Copies these files only when the site is built for one of these targets (<see cref="StaticSiteBuilder.Target"/>),
    /// as <see cref="IncludeIfAttribute"/> does for a page.
    /// </summary>
    public SiteFiles IncludeIf(params string[] targets)
    {
        _includeIf.AddRange(targets);
        return this;
    }

    /// <summary>
    /// Does not copy these files when the site is built for one of these targets (<see cref="StaticSiteBuilder.Target"/>),
    /// as <see cref="ExcludeIfAttribute"/> does for a page.
    /// </summary>
    public SiteFiles ExcludeIf(params string[] targets)
    {
        _excludeIf.AddRange(targets);
        return this;
    }

    internal bool Has(string relativeFile) =>
        (_only.Count == 0 || _only.Any(pattern => pattern.IsMatch(relativeFile))) && !_without.Any(pattern => pattern.IsMatch(relativeFile));

    private static Regex Pattern(string pattern)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        var text = pattern.TrimStart('/');
        var expression = new StringBuilder("^");
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '*' && index + 1 < text.Length && text[index + 1] == '*')
            {
                index++;
                if (index + 1 < text.Length && text[index + 1] == '/')
                {
                    index++;
                    expression.Append("(?:.*/)?");
                }
                else
                {
                    expression.Append(".*");
                }
            }
            else
            {
                expression.Append(text[index] switch
                {
                    '*' => "[^/]*",
                    '?' => "[^/]",
                    var other => Regex.Escape(other.ToString()),
                });
            }
        }

        return new Regex(expression.Append('$').ToString(), RegexOptions.CultureInvariant);
    }
}
