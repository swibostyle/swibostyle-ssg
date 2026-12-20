namespace SwiboStyle.Ssg;

/// <summary>What to do with a list of findings.</summary>
public static class SiteDiagnostics
{
    /// <summary>Whether any finding is an error.</summary>
    public static bool HasErrors(this IEnumerable<SiteDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        return diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>Writes each finding on a line of its own, and says whether any of them is an error.</summary>
    /// <param name="diagnostics">The findings.</param>
    /// <param name="writer">Where to write. The standard error stream when omitted.</param>
    /// <returns><see langword="true"/> when at least one finding is an error.</returns>
    public static bool Write(this IEnumerable<SiteDiagnostic> diagnostics, TextWriter? writer = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        writer ??= Console.Error;
        var errors = false;
        foreach (var diagnostic in diagnostics)
        {
            writer.WriteLine(diagnostic.ToString());
            errors |= diagnostic.Severity == DiagnosticSeverity.Error;
        }

        return errors;
    }
}
