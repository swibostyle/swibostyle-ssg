using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Makes the file a printer asks for out of a PDF: PDF/X-1a, colours as process inks or gray, fonts as outlines.
/// The work is done by Ghostscript, a program of its own that the machine has to have; nothing of it is part of
/// this library.
/// </summary>
/// <remarks>
/// Run it after the print colours were set (<see cref="BookPdfOptions.Colors"/>): colours that are already process
/// inks, spot inks or the registration colour pass through unchanged, and only what is still RGB is converted.
/// </remarks>
public static class BookPdfPress
{
    /// <summary>Writes the file for the printer.</summary>
    /// <param name="pdfFile">The PDF to convert.</param>
    /// <param name="pressFile">Where to write the result. Its directory is created when it does not exist.</param>
    /// <param name="options">What to convert and how to run Ghostscript. The defaults when omitted.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="InvalidOperationException">
    /// Ghostscript could not be started, did not finish in time, reported a failure, or left no file.
    /// The message carries what it printed.
    /// </exception>
    public static async Task WriteAsync(string pdfFile, string pressFile, BookPdfPressOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(pdfFile);
        ArgumentException.ThrowIfNullOrEmpty(pressFile);
        options ??= new();
        if (options.PdfX && options.Colors == BookPdfPressColors.Unchanged)
        {
            throw new ArgumentException("PDF/X-1a has no RGB: choose Cmyk or Gray for the colours, or turn PdfX off.", nameof(options));
        }

        if (!File.Exists(pdfFile))
        {
            throw new FileNotFoundException($"The PDF '{pdfFile}' does not exist.", pdfFile);
        }

        if (options.IccProfile is { } named && !File.Exists(named))
        {
            throw new FileNotFoundException($"The ICC profile '{named}' does not exist.", named);
        }

        var input = Path.GetFullPath(pdfFile);
        var output = Path.GetFullPath(pressFile);
        if (string.Equals(input, output, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new ArgumentException($"The result would be written over the PDF it is made of ('{pressFile}'). Give it another name.", nameof(pressFile));
        }

        var command = options.Command is { Count: > 0 } given ? given
            : Environment.GetEnvironmentVariable("SWIBO_GHOSTSCRIPT") is { Length: > 0 } set ? set.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            : [OperatingSystem.IsWindows() ? "gswin64c" : "gs"];
        var linuxPaths = Path.GetFileNameWithoutExtension(command[0]).Equals("wsl", StringComparison.OrdinalIgnoreCase);
        string Seen(string path) => linuxPaths ? LinuxPath(path) : path;

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.Delete(output);
        var work = Directory.CreateTempSubdirectory("swibo-press-").FullName;
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = command[0],
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            var profile = options.IccProfile is { } icc ? Path.GetFullPath(icc) : null;
            foreach (var argument in Arguments())
            {
                start.ArgumentList.Add(argument);
            }

            IEnumerable<string> Arguments()
            {
                foreach (var leading in command.Skip(1))
                {
                    yield return leading;
                }

                yield return "-dBATCH";
                yield return "-dNOPAUSE";
                yield return "-dQUIET";
                yield return "-dSAFER";
                yield return "-sDEVICE=pdfwrite";
                yield return "-dPDFSETTINGS=/prepress";
                if (options.Colors != BookPdfPressColors.Unchanged)
                {
                    var gray = options.Colors == BookPdfPressColors.Gray;
                    yield return $"-sColorConversionStrategy={(gray ? "Gray" : "CMYK")}";
                    yield return $"-sProcessColorModel={(gray ? "DeviceGray" : "DeviceCMYK")}";
                }

                if (profile is not null)
                {
                    yield return $"--permit-file-read={Seen(profile)}";
                    if (options.Colors == BookPdfPressColors.Cmyk)
                    {
                        yield return $"-sOutputICCProfile={Seen(profile)}";
                    }
                }

                if (options.OutlineFonts)
                {
                    yield return "-dNoOutputFonts";
                }

                if (options.PdfX)
                {
                    yield return "-dPDFX";
                    yield return "-dCompatibilityLevel=1.3";
                }

                foreach (var more in options.Arguments)
                {
                    yield return more;
                }

                yield return $"-sOutputFile={Seen(output)}";
                if (options.PdfX)
                {
                    var marks = Path.Combine(work, "pdfx.ps");
                    File.WriteAllText(marks, PdfXMarks(options, profile is null ? null : Seen(profile), Path.GetFileNameWithoutExtension(output)), Encoding.ASCII);
                    yield return Seen(marks);
                }

                yield return Seen(input);
            }

            var printed = new StringBuilder();
            void Keep(object sender, DataReceivedEventArgs line)
            {
                if (line.Data is { } text)
                {
                    lock (printed)
                    {
                        printed.AppendLine(text);
                    }
                }
            }

            string Printed()
            {
                lock (printed)
                {
                    return printed.Length == 0 ? "" : Environment.NewLine + printed.ToString().TrimEnd();
                }
            }

            using var process = new Process { StartInfo = start };
            process.OutputDataReceived += Keep;
            process.ErrorDataReceived += Keep;
            try
            {
                process.Start();
            }
            catch (Win32Exception missing)
            {
                throw new InvalidOperationException(
                    $"Could not start '{command[0]}' to convert the PDF: {missing.Message} "
                    + "Install Ghostscript, or say how to run it in BookPdfPressOptions.Command or in the environment variable SWIBO_GHOSTSCRIPT.",
                    missing);
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(options.Timeout);
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
                File.Delete(output);
                cancellationToken.ThrowIfCancellationRequested();
                throw new InvalidOperationException($"Converting the PDF took longer than {options.Timeout} and was stopped.{Printed()}");
            }

            if (process.ExitCode != 0)
            {
                File.Delete(output);
                throw new InvalidOperationException($"Ghostscript ended with code {process.ExitCode} and the PDF was not converted.{Printed()}");
            }

            if (!File.Exists(output))
            {
                throw new InvalidOperationException($"Ghostscript ended without an error, and '{pressFile}' was not written.{Printed()}");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// What Ghostscript is told before the PDF, in the pdfmark notation: the document is PDF/X-1a, and which
    /// printing condition it is made for, with the profile when one is given.
    /// </summary>
    private static string PdfXMarks(BookPdfPressOptions options, string? profile, string title)
    {
        var marks = new StringBuilder("%!\n");
        marks.Append($"[ /Title {Text(title)} /Trapped /False /GTS_PDFXVersion (PDF/X-1a:2001) /GTS_PDFXConformance (PDF/X-1a:2001) /DOCINFO pdfmark\n");
        if (profile is not null)
        {
            marks.Append("[ /_objdef {SwiboProfile} /type /stream /OBJ pdfmark\n");
            marks.Append($"[ {{SwiboProfile}} << /N {(options.Colors == BookPdfPressColors.Gray ? 1 : 4)} >> /PUT pdfmark\n");
            marks.Append($"[ {{SwiboProfile}} {Bytes(Encoding.UTF8.GetBytes(profile))} (r) file /PUT pdfmark\n");
        }

        marks.Append("[ /_objdef {SwiboOutputIntent} /type /dict /OBJ pdfmark\n");
        marks.Append($"[ {{SwiboOutputIntent}} << /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier {Text(options.OutputCondition)} /RegistryName (http://www.color.org) /Info {Text(options.OutputCondition)}");
        marks.Append(profile is null ? "" : " /DestOutputProfile {SwiboProfile}").Append(" >> /PUT pdfmark\n");
        marks.Append("[ {Catalog} << /OutputIntents [ {SwiboOutputIntent} ] >> /PUT pdfmark\n");
        return marks.ToString();

        static string Text(string value) =>
            value.All(one => one is >= ' ' and < (char)127 and not ('(' or ')' or '\\'))
                ? $"({value})"
                : Bytes([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(value)]);

        static string Bytes(byte[] value) => $"<{Convert.ToHexString(value)}>";
    }

    /// <summary>A Windows path as the Linux side of WSL sees it: <c>C:\a\b</c> is <c>/mnt/c/a/b</c>.</summary>
    private static string LinuxPath(string path) =>
        path.Length > 2 && path[1] == ':' && char.IsAsciiLetter(path[0])
            ? $"/mnt/{char.ToLowerInvariant(path[0])}{path[2..].Replace('\\', '/')}"
            : path.Replace('\\', '/');
}
