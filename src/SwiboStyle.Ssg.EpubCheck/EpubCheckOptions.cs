namespace SwiboStyle.Ssg.EpubCheck;

/// <summary>How <see cref="EpubCheckRunner"/> checks a book.</summary>
public sealed record EpubCheckOptions
{
    /// <summary>The profile to check against, as EPUBCheck names it: <c>default</c>, <c>dict</c>, <c>edupub</c>, <c>idx</c> or <c>preview</c>. Null for the default.</summary>
    public string? Profile { get; init; }

    /// <summary>The language of the messages, such as <c>ja</c>. Null for English.</summary>
    public string? Locale { get; init; }

    /// <summary>Whether to report what EPUBCheck calls information and usage, as <see cref="DiagnosticSeverity.Info"/>.</summary>
    public bool IncludeInfo { get; init; }
}
