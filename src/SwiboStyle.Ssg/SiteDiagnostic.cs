using System.Globalization;

namespace SwiboStyle.Ssg;

/// <summary>
/// One finding of a check: what is wrong, how much it matters, and where. Checks of sources and checks of what
/// was written report the same type, so that one list can hold both.
/// </summary>
/// <param name="Id">The identifier of the rule that found it, without spaces, such as <c>SSG101</c>.</param>
/// <param name="Severity">How much it matters.</param>
/// <param name="Message">What is wrong, in a sentence.</param>
public sealed record SiteDiagnostic(string Id, DiagnosticSeverity Severity, string Message)
{
    /// <summary>The file it was found in, when there is one.</summary>
    public string? File { get; init; }

    /// <summary>The line in <see cref="File"/>, counted from 1, when it is known.</summary>
    public int? Line { get; init; }

    /// <summary>The column in <see cref="Line"/>, counted from 1, when it is known.</summary>
    public int? Column { get; init; }

    /// <summary>
    /// The standards and guides the finding bears on, each as a short name such as <c>WCAG 1.1.1</c>. They say why
    /// the rule exists; a book without findings is not thereby shown to conform to any of them.
    /// </summary>
    public IReadOnlyList<string> References { get; init; } = [];

    /// <summary>
    /// The finding on one line, in the form compilers print (<c>file(line,column): warning ID: message</c>),
    /// which editors and build servers know how to read. <see cref="References"/> follow the message in parentheses.
    /// </summary>
    public override string ToString()
    {
        var place = (File, Line, Column) switch
        {
            (null, _, _) => "",
            (var file, null, _) => file,
            (var file, { } line, null) => string.Create(CultureInfo.InvariantCulture, $"{file}({line})"),
            (var file, { } line, { } column) => string.Create(CultureInfo.InvariantCulture, $"{file}({line},{column})"),
        };
        var severity = Severity switch
        {
            DiagnosticSeverity.Error => "error",
            DiagnosticSeverity.Warning => "warning",
            _ => "info",
        };
        var references = References.Count == 0 ? "" : $" ({string.Join("; ", References)})";
        return $"{(place.Length == 0 ? "" : place + ": ")}{severity} {Id}: {Message}{references}";
    }
}
