namespace SwiboStyle.Ssg;

/// <summary>What the preview answers to one request.</summary>
internal sealed record PreviewResponse(int Status, string ContentType, byte[] Body)
{
    /// <summary>Where the browser is sent instead, for a redirect.</summary>
    public string? Location { get; init; }
}
