using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Makes a PDF of a written book for printing, by running the Vivliostyle CLI on the EPUB file.
/// </summary>
/// <remarks>
/// The CLI is a program of its own that the machine has to have (it needs Node.js); nothing of it is part of
/// this library. It lays the book out in a browser, so the result follows the stylesheet of the book.
/// </remarks>
public static class BookPdf
{
    /// <summary>Writes a PDF of an EPUB file.</summary>
    /// <param name="epubFile">The book, as <c>WriteEpubAsync</c> wrote it.</param>
    /// <param name="pdfFile">Where to write the PDF. Its directory is created when it does not exist.</param>
    /// <param name="options">How to run the CLI. The defaults when omitted.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="InvalidOperationException">
    /// The program could not be started, did not finish in time, reported a failure, or left no PDF.
    /// The message carries what the program printed.
    /// </exception>
    public static async Task WriteAsync(string epubFile, string pdfFile, BookPdfOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(epubFile);
        ArgumentException.ThrowIfNullOrEmpty(pdfFile);
        options ??= new();
        if (options.Command.Count == 0 || string.IsNullOrWhiteSpace(options.Command[0]))
        {
            throw new ArgumentException("The command that runs the Vivliostyle CLI is empty.", nameof(options));
        }

        if (!File.Exists(epubFile))
        {
            throw new FileNotFoundException($"The book '{epubFile}' does not exist. Write it before making a PDF of it.", epubFile);
        }

        var output = Path.GetFullPath(pdfFile);
        if (string.Equals(output, Path.GetFullPath(epubFile), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new ArgumentException($"The PDF would be written over the book it is made of ('{pdfFile}'). Give it another name.", nameof(pdfFile));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.Delete(output);

        var start = new ProcessStartInfo
        {
            FileName = Program(options.Command[0]),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in Arguments(Path.GetFullPath(epubFile), output, options))
        {
            start.ArgumentList.Add(argument);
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
                $"Could not start '{options.Command[0]}' to make the PDF: {missing.Message} "
                + "The Vivliostyle CLI needs Node.js; install it, or name the program in BookPdfOptions.Command.",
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
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException($"Making the PDF took longer than {options.Timeout} and was stopped.{Printed()}");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"The Vivliostyle CLI ended with code {process.ExitCode} and made no PDF.{Printed()}");
        }

        if (!File.Exists(output))
        {
            throw new InvalidOperationException($"The Vivliostyle CLI ended without an error, and '{pdfFile}' was not written.{Printed()}");
        }

        string Printed()
        {
            lock (printed)
            {
                return printed.Length == 0 ? "" : Environment.NewLine + printed.ToString().TrimEnd();
            }
        }
    }

    private static IEnumerable<string> Arguments(string epubFile, string pdfFile, BookPdfOptions options)
    {
        foreach (var leading in options.Command.Skip(1))
        {
            yield return leading;
        }

        yield return "build";
        yield return epubFile;
        yield return "--output";
        yield return pdfFile;
        if (options.Size is { Length: > 0 } size)
        {
            yield return "--size";
            yield return size;
        }

        if (options.CropMarks)
        {
            yield return "--crop-marks";
        }

        if (options.Bleed is { Length: > 0 } bleed)
        {
            yield return "--bleed";
            yield return bleed;
        }

        if (options.Browser is { Length: > 0 } browser)
        {
            yield return "--executable-browser";
            yield return browser;
        }

        foreach (var more in options.Arguments)
        {
            yield return more;
        }
    }

    /// <summary>
    /// The file to start for a command. On Windows the tools of Node.js are scripts (<c>npx.cmd</c>),
    /// which are not found by their bare name, so the search path is looked through with the usual extensions.
    /// </summary>
    private static string Program(string command)
    {
        if (!OperatingSystem.IsWindows() || Path.HasExtension(command) || command.Contains('/') || command.Contains('\\'))
        {
            return command;
        }

        var extensions = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(directory, command + extension);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return command;
    }
}
