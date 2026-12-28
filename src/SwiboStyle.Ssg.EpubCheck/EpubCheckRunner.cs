using com.adobe.epubcheck.api;
using com.adobe.epubcheck.messages;
using com.adobe.epubcheck.util;
using Checker = com.adobe.epubcheck.api.EpubCheck;

namespace SwiboStyle.Ssg.EpubCheck;

/// <summary>
/// Runs EPUBCheck on a written EPUB file, inside this process. Needs no Java runtime.
/// The identifier of each finding is EPUBCheck's own, such as <c>RSC-005</c>.
/// </summary>
public static class EpubCheckRunner
{
    private static readonly Lock Gate = new();

    /// <summary>The version of EPUBCheck that runs.</summary>
    public static string Version => Checker.version();

    /// <summary>Checks an EPUB file.</summary>
    /// <param name="epubFile">The file.</param>
    /// <param name="options">How to check. Null for the defaults.</param>
    /// <returns>What EPUBCheck found. Files inside the book are named as the file of the book, a slash, and the path inside it.</returns>
    public static IReadOnlyList<SiteDiagnostic> Check(string epubFile, EpubCheckOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(epubFile);
        options ??= new();
        if (!File.Exists(epubFile))
        {
            throw new FileNotFoundException($"There is no file '{epubFile}' to check.", epubFile);
        }

        var report = new Findings(epubFile, options.IncludeInfo);
        report.setReportingLevel(options.IncludeInfo ? ReportingLevel.Usage : ReportingLevel.Warning);
        if (options.Locale is { } locale)
        {
            report.setLocale(java.util.Locale.forLanguageTag(locale));
        }

        var profile = options.Profile is { } name ? Profile(name) : EPUBProfile.DEFAULT;
        lock (Gate)
        {
            // The stylesheet processor inside EPUBCheck writes notes about its own schemas to the error stream.
            var errors = java.lang.System.err;
            java.lang.System.setErr(new java.io.PrintStream(new java.io.ByteArrayOutputStream()));
            try
            {
                new Checker(new java.io.File(Path.GetFullPath(epubFile)), report, profile).doValidate();
            }
            finally
            {
                java.lang.System.setErr(errors);
            }
        }

        return report.Found;
    }

    private static EPUBProfile Profile(string name)
    {
        foreach (var profile in EPUBProfile.values())
        {
            if (string.Equals(profile.name(), name, StringComparison.OrdinalIgnoreCase))
            {
                return profile;
            }
        }

        throw new ArgumentException($"EPUBCheck has no profile '{name}'.", nameof(name));
    }

    private sealed class Findings(string epubFile, bool includeInfo) : MasterReport
    {
        public List<SiteDiagnostic> Found { get; } = [];

        protected override void message(Message message, EPUBLocation location, params object[] args)
        {
            var severity = message.getSeverity();
            DiagnosticSeverity? level =
                severity == Severity.FATAL || severity == Severity.ERROR ? DiagnosticSeverity.Error
                : severity == Severity.WARNING ? DiagnosticSeverity.Warning
                : includeInfo && (severity == Severity.INFO || severity == Severity.USAGE) ? DiagnosticSeverity.Info
                : null;
            if (level is not { } known)
            {
                return;
            }

            var path = location?.getPath();
            var inside = string.IsNullOrEmpty(path) || IsTheBook(path);
            Found.Add(new(message.getID().toString(), known, message.getMessage(args))
            {
                File = inside ? epubFile : $"{epubFile}/{path}",
                Line = location is not null && location.getLine() > 0 ? location.getLine() : null,
                Column = location is not null && location.getLine() > 0 && location.getColumn() > 0 ? location.getColumn() : null,
            });
        }

        private bool IsTheBook(string path)
            => string.Equals(Path.GetFileName(path), Path.GetFileName(epubFile), StringComparison.Ordinal);

        public override void info(string resource, FeatureEnum feature, string value)
        {
        }

        public override int generate() => 0;

        public override void initialize()
        {
        }
    }
}
