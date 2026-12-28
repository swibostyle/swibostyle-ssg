namespace SwiboStyle.Ssg.Epub;

/// <summary>One statement in the metadata of a package, beyond what <see cref="EpubBook"/> has properties for.</summary>
public sealed record EpubMeta
{
    private EpubMeta(string name, string value, bool legacy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);
        Name = name;
        Value = value;
        IsLegacy = legacy;
    }

    /// <summary>The property, or the name of a statement in the older form.</summary>
    public string Name { get; }

    /// <summary>What is said.</summary>
    public string Value { get; }

    /// <summary>Whether the statement is written in the older form, <c>&lt;meta name="…" content="…"/&gt;</c>.</summary>
    public bool IsLegacy { get; }

    /// <summary>A statement written as <c>&lt;meta property="…"&gt;…&lt;/meta&gt;</c>, such as <c>ebpaj:guide-version</c>.</summary>
    public static EpubMeta Property(string property, string value) => new(property, value, legacy: false);

    /// <summary>
    /// A statement written in the older form, <c>&lt;meta name="…" content="…"/&gt;</c>, which some reading systems
    /// and stores still read, such as <c>original-resolution</c>.
    /// </summary>
    public static EpubMeta Named(string name, string content) => new(name, content, legacy: true);
}
