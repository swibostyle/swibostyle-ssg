namespace SwiboStyle.Ssg;

/// <summary>How much a finding matters.</summary>
public enum DiagnosticSeverity
{
    /// <summary>Worth knowing; nothing has to change.</summary>
    Info,

    /// <summary>Probably a mistake. A build goes on.</summary>
    Warning,

    /// <summary>A mistake that should stop a build.</summary>
    Error,
}
