namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Changes the images of a book on their way in: scaling one down to what stores accept, or cutting the bleed off a page
/// drawn for print. A book that sets <see cref="EpubBook.Images"/> has each of its images passed through here.
/// </summary>
public interface IBookImages
{
    /// <summary>Returns the bytes to put in the book for an image, in the same format, or null to put it in as it is.</summary>
    byte[]? Process(BookImageSource image);
}

/// <summary>An image of a book, before it is put in.</summary>
/// <param name="Path">The site path of the image, such as <c>/image/cover.jpg</c>.</param>
/// <param name="MediaType">Its media type, such as <c>image/jpeg</c>.</param>
/// <param name="Content">The file.</param>
public sealed record BookImageSource(string Path, string MediaType, byte[] Content);
