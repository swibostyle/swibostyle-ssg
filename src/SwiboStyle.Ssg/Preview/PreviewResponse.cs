namespace SwiboStyle.Ssg;

/// <summary>What the preview answers to one request.</summary>
internal sealed record PreviewResponse(int Status, string ContentType, byte[] Body);
