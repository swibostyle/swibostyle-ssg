using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// The Vivliostyle viewer that <see cref="BookPdf"/> opens in a browser: a set of static files, published under
/// AGPL-3.0. Nothing of it is part of this library; it is fetched once as the package its authors published,
/// at one fixed version, and only used when its content is exactly the expected one.
/// </summary>
public static class BookPdfViewer
{
    private const string Sha512 = "GasBWFCOgYKWM7rfi9bj85438/GXdaA7bAW5r0NE7jX9cW2gYBS5zKeyXdjolaLkGOhv7ZeIoXSfgrlNKIgKHg==";

    /// <summary>The version of the viewer that is fetched.</summary>
    public static string Version => "2.47.2";

    /// <summary>Where the package of that version is published.</summary>
    public static Uri PackageUri { get; } = new($"https://registry.npmjs.org/@vivliostyle/viewer/-/viewer-{Version}.tgz");

    /// <summary>
    /// The directory of the viewer on this machine, fetched first when it is not there yet. It is kept under the
    /// local application data of the user.
    /// </summary>
    /// <exception cref="InvalidOperationException">The package could not be fetched, or is not the expected one.</exception>
    public static Task<string> EnsureAsync(CancellationToken cancellationToken = default) => EnsureAsync(null, cancellationToken);

    /// <summary>
    /// The directory of the viewer on this machine, fetched first when it is not there yet. It is kept under
    /// <paramref name="cacheDirectory"/>, or under the local application data of the user when that is null.
    /// </summary>
    /// <exception cref="InvalidOperationException">The package could not be fetched, or is not the expected one.</exception>
    public static async Task<string> EnsureAsync(string? cacheDirectory, CancellationToken cancellationToken = default)
    {
        var cache = cacheDirectory is { Length: > 0 }
            ? cacheDirectory
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "SwiboStyle.Ssg");
        var directory = Path.Combine(cache, "vivliostyle-viewer", Version);
        if (File.Exists(Path.Combine(directory, "index.html")))
        {
            return directory;
        }

        using var client = new HttpClient();
        byte[] package;
        try
        {
            package = await client.GetByteArrayAsync(PackageUri, cancellationToken);
        }
        catch (HttpRequestException failed)
        {
            throw new InvalidOperationException(
                $"The Vivliostyle viewer {Version} could not be fetched from {PackageUri}: {failed.Message} "
                + "Fetch the package another way and unpack it with BookPdfViewer.InstallAsync, or name a viewer in BookPdfOptions.ViewerDirectory.",
                failed);
        }

        using var stream = new MemoryStream(package);
        await InstallAsync(stream, directory, replace: false, cancellationToken);
        return directory;
    }

    /// <summary>
    /// Unpacks the package of the viewer into a directory, after checking that it is the expected one.
    /// </summary>
    /// <param name="package">The package (<c>.tgz</c>) of version <see cref="Version"/>, as published.</param>
    /// <param name="directory">Where the files of the viewer go. What is there is replaced.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="InvalidOperationException">The content is not that of the expected package.</exception>
    public static Task InstallAsync(Stream package, string directory, CancellationToken cancellationToken = default) =>
        InstallAsync(package, directory, replace: true, cancellationToken);

    /// <summary>
    /// Without <paramref name="replace"/>, a viewer that another run put there in the meantime is kept and used:
    /// runs that start together on an empty cache do not take the files away from each other.
    /// </summary>
    private static async Task InstallAsync(Stream package, string directory, bool replace, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrEmpty(directory);
        using var bytes = new MemoryStream();
        await package.CopyToAsync(bytes, cancellationToken);
        var hash = Convert.ToBase64String(SHA512.HashData(bytes.GetBuffer().AsSpan(0, (int)bytes.Length)));
        if (hash != Sha512)
        {
            throw new InvalidOperationException(
                $"The package is not the Vivliostyle viewer {Version} that was expected (its SHA-512 is {hash}). Nothing of it was unpacked.");
        }

        var target = Path.GetFullPath(directory);
        var staging = target + ".tmp-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            bytes.Position = 0;
            await using var unzipped = new GZipStream(bytes, CompressionMode.Decompress);
            await using var tar = new TarReader(unzipped);
            const string Prefix = "package/lib/";
            while (await tar.GetNextEntryAsync(cancellationToken: cancellationToken) is { } entry)
            {
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !entry.Name.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var file = Path.GetFullPath(Path.Combine(staging, entry.Name[Prefix.Length..]));
                if (!file.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await using var written = File.Create(file);
                if (entry.DataStream is { } data)
                {
                    await data.CopyToAsync(written, cancellationToken);
                }
            }

            var index = Path.Combine(target, "index.html");
            if (!replace && File.Exists(index))
            {
                return;
            }

            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            try
            {
                Directory.Move(staging, target);
            }
            catch (IOException) when (!replace && File.Exists(index))
            {
            }
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }
}
