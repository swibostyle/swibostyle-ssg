using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using SwiboStyle.Ssg.Epub.Pdf;

namespace SwiboStyle.Ssg.Epub;

/// <summary>
/// Makes a PDF of a written book for printing: a browser on this machine opens the book in the Vivliostyle viewer,
/// which lays it out page by page, and prints the result.
/// </summary>
/// <remarks>
/// The browser has to be installed; the viewer is provided by <see cref="BookPdfViewer"/>. Both are served the
/// book from an address that only this machine can reach, and nothing leaves the machine.
/// </remarks>
public static class BookPdf
{
    private static readonly string[] BrowserNames =
        ["google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "chrome", "microsoft-edge", "msedge"];

    /// <summary>Writes a PDF of an EPUB file.</summary>
    /// <param name="epubFile">The book, as <c>WriteEpubAsync</c> wrote it.</param>
    /// <param name="pdfFile">Where to write the PDF. Its directory is created when it does not exist.</param>
    /// <param name="options">The browser, the viewer and the page. The defaults when omitted.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="InvalidOperationException">
    /// No browser was found or it could not be started, the book did not finish laying out in time,
    /// or the browser reported a failure. The message carries what the browser and the viewer reported.
    /// </exception>
    public static async Task WriteAsync(string epubFile, string pdfFile, BookPdfOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(epubFile);
        ArgumentException.ThrowIfNullOrEmpty(pdfFile);
        options ??= new();
        if (!File.Exists(epubFile))
        {
            throw new FileNotFoundException($"The book '{epubFile}' does not exist. Write it before making a PDF of it.", epubFile);
        }

        var output = Path.GetFullPath(pdfFile);
        if (string.Equals(output, Path.GetFullPath(epubFile), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new ArgumentException($"The PDF would be written over the book it is made of ('{pdfFile}'). Give it another name.", nameof(pdfFile));
        }

        var style = PageStyle(options);
        var colors = Table(options.Colors);
        var browser = FindBrowser(options.Browser);
        if (options.ViewerDirectory is { } named && !File.Exists(Path.Combine(named, "index.html")))
        {
            throw new DirectoryNotFoundException($"'{named}' does not hold the Vivliostyle viewer: it has no index.html.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(options.Timeout);
        var work = Directory.CreateTempSubdirectory("swibo-pdf-").FullName;
        var reported = new Reported();
        try
        {
            var viewer = options.ViewerDirectory ?? await BookPdfViewer.EnsureAsync(limit.Token);
            var book = Path.Combine(work, "book");
            ZipFile.ExtractToDirectory(epubFile, book);
            var package = PackageDocument(book, epubFile);

            using var files = LocalFiles.Start(new() { ["viewer"] = Path.GetFullPath(viewer), ["book"] = book });
            _ = files.ServeAsync(limit.Token);
            var address = $"{files.Address}viewer/index.html#src={files.Address}book/{package}&bookMode=true&renderAllPages=true{style}";

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.Delete(output);
            using var process = StartBrowser(browser, Path.Combine(work, "profile"), options, reported, out var endpoint);
            try
            {
                var socketAddress = await endpoint.Task.WaitAsync(limit.Token);
                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(new Uri(socketAddress), limit.Token);
                var devTools = new DevTools(socket, reported);
                var sheets = await PrintAsync(devTools, address, output, limit.Token);
                await devTools.SendAsync("Browser.close", null, null, limit.Token);
                Finish(output, sheets, colors);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
        catch (Exception stopped) when (stopped is OperationCanceledException or WebSocketException)
        {
            File.Delete(output);
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException(
                stopped is OperationCanceledException
                    ? $"Making the PDF took longer than {options.Timeout} and was stopped.{reported}"
                    : $"The browser stopped answering while the PDF was made: {stopped.Message}{reported}",
                stopped);
        }
        catch (InvalidOperationException failed)
        {
            File.Delete(output);
            throw new InvalidOperationException(failed.Message + reported, failed);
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
    /// Replaces RGB colours of a PDF with print colours, in place. This is what <see cref="BookPdfOptions.Colors"/>
    /// does for a PDF that <see cref="WriteAsync"/> makes; it is here for a PDF that was made earlier.
    /// </summary>
    /// <param name="pdfFile">The PDF. It is rewritten only when a colour of the table is found in it.</param>
    /// <param name="colors">RGB colours (<c>#rrggbb</c>) and what each is replaced with.</param>
    /// <returns>How many colour settings were replaced.</returns>
    /// <exception cref="InvalidOperationException">The file cannot be read as a PDF.</exception>
    public static int ReplaceColors(string pdfFile, IReadOnlyDictionary<string, BookPdfColor> colors)
    {
        ArgumentException.ThrowIfNullOrEmpty(pdfFile);
        ArgumentNullException.ThrowIfNull(colors);
        return Finish(pdfFile, [], Table(colors));
    }

    private static Dictionary<string, BookPdfColor> Table(IReadOnlyDictionary<string, BookPdfColor> colors) =>
        colors.ToDictionary(pair => BookPdfColor.Key(pair.Key), pair => pair.Value ?? throw new ArgumentException($"The colour '{pair.Key}' has no replacement.", nameof(colors)));

    /// <summary>
    /// What is added to the PDF the browser wrote: the trim box and the bleed box of each page, where the viewer
    /// laid a sheet out larger than the page, and the print colours.
    /// </summary>
    private static int Finish(string pdfFile, IReadOnlyList<Sheet?> sheets, Dictionary<string, BookPdfColor> colors)
    {
        if (colors.Count == 0 && !sheets.Any(sheet => sheet is not null))
        {
            return 0;
        }

        try
        {
            var document = PdfDocument.Open(pdfFile);
            var update = new PdfUpdate(document);
            var index = 0;
            foreach (var (page, reference, inherited) in document.Pages())
            {
                if (index < sheets.Count && sheets[index] is { } sheet
                    && document.Resolve(page["MediaBox"] ?? inherited["MediaBox"]) is List<object?> { Count: 4 } media)
                {
                    var box = media.Select(value => Convert.ToDouble(document.Resolve(value), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    var edited = update.Edit(reference.Number, page);
                    edited["BleedBox"] = Box(box, sheet, sheet.Bleed);
                    edited["TrimBox"] = Box(box, sheet, sheet.Trim);
                }

                index++;
            }

            var replaced = colors.Count > 0 ? PdfInks.Run(document, update, colors).Replaced : 0;
            if (update.HasChanges)
            {
                var temporary = pdfFile + ".tmp-" + Guid.NewGuid().ToString("N");
                update.Save(temporary);
                File.Move(temporary, pdfFile, overwrite: true);
            }

            return replaced;
        }
        catch (PdfFormatException unreadable)
        {
            throw new InvalidOperationException($"'{pdfFile}' cannot be read as a PDF: {unreadable.Message}", unreadable);
        }

        static List<object?> Box(double[] media, Sheet sheet, Insets insets)
        {
            const double Points = 0.75;
            var left = Math.Clamp(media[0] + (insets.Left * Points), media[0], media[2]);
            var right = Math.Clamp(media[0] + ((sheet.Width - insets.Right) * Points), left, media[2]);
            var top = Math.Clamp(media[3] - (insets.Top * Points), media[1], media[3]);
            var bottom = Math.Clamp(media[3] - ((sheet.Height - insets.Bottom) * Points), media[1], top);
            return [Math.Round(left, 3), Math.Round(bottom, 3), Math.Round(right, 3), Math.Round(top, 3)];
        }
    }

    /// <summary>Distances from the edges of a sheet, in CSS pixels.</summary>
    private readonly record struct Insets(double Top, double Right, double Bottom, double Left);

    /// <summary>A sheet the viewer laid out larger than the page: its size, and where the bleed and the page end.</summary>
    private sealed record Sheet(double Width, double Height, Insets Bleed, Insets Trim);

    private static async Task<IReadOnlyList<Sheet?>> PrintAsync(DevTools devTools, string address, string output, CancellationToken stopping)
    {
        var target = await devTools.SendAsync("Target.createTarget", new JsonObject { ["url"] = "about:blank" }, null, stopping);
        var attached = await devTools.SendAsync(
            "Target.attachToTarget",
            new JsonObject { ["targetId"] = target["targetId"]!.GetValue<string>(), ["flatten"] = true },
            null,
            stopping);
        var session = attached["sessionId"]!.GetValue<string>();
        await devTools.SendAsync("Runtime.enable", null, session, stopping);
        await devTools.SendAsync("Page.enable", null, session, stopping);
        await devTools.SendAsync("Page.navigate", new JsonObject { ["url"] = address }, session, stopping);

        const string State = """
            (() => {
              const viewer = window.coreViewer;
              if (!viewer || viewer.readyState !== 'complete' || document.fonts.status !== 'loaded') return -1;
              return document.querySelectorAll('[data-vivliostyle-page-container]').length;
            })()
            """;
        while (true)
        {
            var state = await devTools.SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = State, ["returnByValue"] = true }, session, stopping);
            var pages = state["result"]?["value"]?.GetValue<int>() ?? -1;
            if (pages > 0)
            {
                break;
            }

            if (pages == 0)
            {
                throw new InvalidOperationException("The viewer finished and laid out no page. The book may have no readable content document.");
            }

            await Task.Delay(100, stopping);
        }

        const string Sheets = """
            JSON.stringify([...document.querySelectorAll('[data-vivliostyle-page-container]')].map(sheet => {
              const box = sheet.querySelector('[data-vivliostyle-bleed-box]');
              if (!box) return null;
              const px = value => parseFloat(value) || 0;
              const s = box.style;
              return [px(sheet.style.width), px(sheet.style.height),
                px(s.top), px(s.right), px(s.bottom), px(s.left),
                px(s.paddingTop), px(s.paddingRight), px(s.paddingBottom), px(s.paddingLeft)];
            }))
            """;
        var measured = await devTools.SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = Sheets, ["returnByValue"] = true }, session, stopping);
        var sheets = (JsonNode.Parse(measured["result"]?["value"]?.GetValue<string>() ?? "[]") as JsonArray ?? [])
            .Select(one => one is JsonArray { Count: 10 } values && values.Select(value => value!.GetValue<double>()).ToArray() is var v && v[2..].Any(inset => inset > 0)
                ? new Sheet(v[0], v[1], new(v[2], v[3], v[4], v[5]), new(v[2] + v[6], v[3] + v[7], v[4] + v[8], v[5] + v[9]))
                : null)
            .ToList();

        await devTools.SendAsync("Emulation.setEmulatedMedia", new JsonObject { ["media"] = "print" }, session, stopping);
        var printed = await devTools.SendAsync(
            "Page.printToPDF",
            new JsonObject
            {
                ["printBackground"] = true,
                ["preferCSSPageSize"] = true,
                ["marginTop"] = 0,
                ["marginBottom"] = 0,
                ["marginLeft"] = 0,
                ["marginRight"] = 0,
                ["transferMode"] = "ReturnAsStream",
            },
            session,
            stopping);
        var handle = printed["stream"]!.GetValue<string>();
        await using var file = File.Create(output);
        while (true)
        {
            var part = await devTools.SendAsync("IO.read", new JsonObject { ["handle"] = handle, ["size"] = 1 << 20 }, session, stopping);
            var data = part["data"]?.GetValue<string>() ?? "";
            var bytes = part["base64Encoded"]?.GetValue<bool>() == true ? Convert.FromBase64String(data) : Encoding.UTF8.GetBytes(data);
            await file.WriteAsync(bytes, stopping);
            if (part["eof"]?.GetValue<bool>() == true)
            {
                break;
            }
        }

        await devTools.SendAsync("IO.close", new JsonObject { ["handle"] = handle }, session, stopping);
        return sheets;
    }

    /// <summary>The page rules the options ask for, as the style parameter of the viewer; empty when there are none.</summary>
    private static string PageStyle(BookPdfOptions options)
    {
        var rules = new StringBuilder();
        if (options.Size is { Length: > 0 } size)
        {
            rules.Append("size:").Append(Declaration(size, nameof(options.Size))).Append(';');
        }

        if (options.CropMarks)
        {
            rules.Append("marks:crop cross;");
        }

        if (options.Bleed is { Length: > 0 } bleed)
        {
            rules.Append("bleed:").Append(Declaration(bleed, nameof(options.Bleed))).Append(';');
        }

        return rules.Length == 0 ? "" : "&style=data:," + Uri.EscapeDataString($"@page{{{rules}}}");

        static string Declaration(string value, string name) =>
            value.AsSpan().IndexOfAny(";{}") < 0
                ? value.Replace(',', ' ')
                : throw new ArgumentException($"'{value}' is not a value for {name}: it is written as in CSS, without ';' or braces.", "options");
    }

    /// <summary>The path of the package document inside the unpacked book, as its container file names it.</summary>
    private static string PackageDocument(string book, string epubFile)
    {
        var container = Path.Combine(book, "META-INF", "container.xml");
        var path = File.Exists(container)
            ? XDocument.Load(container).Descendants().FirstOrDefault(element => element.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value
            : null;
        return path is { Length: > 0 } && File.Exists(Path.Combine(book, path))
            ? string.Join('/', path.Split('/').Select(Uri.EscapeDataString))
            : throw new InvalidOperationException($"'{epubFile}' is not a book that can be opened: its container file names no package document.");
    }

    private static string FindBrowser(string? named)
    {
        named ??= Environment.GetEnvironmentVariable("SWIBO_BROWSER") is { Length: > 0 } set ? set : null;
        var extensions = OperatingSystem.IsWindows() ? new[] { "", ".exe" } : [""];
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        string? OnPath(string name) =>
            directories.SelectMany(directory => extensions.Select(extension => Path.Combine(directory, name + extension))).FirstOrDefault(File.Exists);

        if (named is not null)
        {
            return File.Exists(named) ? named
                : !named.Contains('/') && !named.Contains('\\') && OnPath(named) is { } found ? found
                : throw new InvalidOperationException($"The browser '{named}' that should make the PDF was not found.");
        }

        IEnumerable<string> places = OperatingSystem.IsWindows()
            ? new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData }
                .Select(Environment.GetFolderPath)
                .Where(folder => folder.Length > 0)
                .SelectMany(folder => new[]
                {
                    Path.Combine(folder, "Google", "Chrome", "Application", "chrome.exe"),
                    Path.Combine(folder, "Microsoft", "Edge", "Application", "msedge.exe"),
                })
            : OperatingSystem.IsMacOS()
                ?
                [
                    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
                    "/Applications/Chromium.app/Contents/MacOS/Chromium",
                    "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
                ]
                : [];
        return BrowserNames.Select(OnPath).FirstOrDefault(found => found is not null)
            ?? places.FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException(
                "No browser was found to make the PDF. Install Chrome, Chromium or Edge, "
                + "or name one in BookPdfOptions.Browser or in the environment variable SWIBO_BROWSER.");
    }

    private static Process StartBrowser(string browser, string profile, BookPdfOptions options, Reported reported, out TaskCompletionSource<string> endpoint)
    {
        var start = new ProcessStartInfo
        {
            FileName = browser,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        IEnumerable<string> more = options.BrowserArguments.Count > 0
            ? options.BrowserArguments
            : (Environment.GetEnvironmentVariable("SWIBO_BROWSER_ARGUMENTS") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var argument in (string[])
                 [
                     "--headless=new", "--remote-debugging-port=0", $"--user-data-dir={profile}", "--no-first-run",
                     "--no-default-browser-check", "--disable-extensions", "--disable-background-networking", .. more, "about:blank",
                 ])
        {
            start.ArgumentList.Add(argument);
        }

        var found = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        void Line(object sender, DataReceivedEventArgs line)
        {
            const string Marker = "DevTools listening on ";
            if (line.Data is not { } text)
            {
                return;
            }

            if (text.StartsWith(Marker, StringComparison.Ordinal))
            {
                found.TrySetResult(text[Marker.Length..].Trim());
            }
            else
            {
                reported.Add(text);
            }
        }

        process.OutputDataReceived += Line;
        process.ErrorDataReceived += Line;
        process.Exited += (_, _) => found.TrySetException(
            new InvalidOperationException($"The browser '{browser}' ended (code {process.ExitCode}) before it could be told what to do."));
        try
        {
            process.Start();
        }
        catch (Win32Exception failed)
        {
            process.Dispose();
            throw new InvalidOperationException($"Could not start the browser '{browser}' to make the PDF: {failed.Message}", failed);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        endpoint = found;
        return process;
    }

    /// <summary>What the browser and the viewer said that may explain a failure; the last lines only.</summary>
    private sealed class Reported
    {
        private readonly Queue<string> _lines = new();

        public void Add(string line)
        {
            lock (_lines)
            {
                _lines.Enqueue(line.Length > 500 ? line[..500] : line);
                if (_lines.Count > 20)
                {
                    _lines.Dequeue();
                }
            }
        }

        public override string ToString()
        {
            lock (_lines)
            {
                return _lines.Count == 0 ? "" : Environment.NewLine + string.Join(Environment.NewLine, _lines);
            }
        }
    }

    /// <summary>One connection to the browser: a command is sent and its answer awaited; errors of the page are kept on the way.</summary>
    private sealed class DevTools(ClientWebSocket socket, Reported reported)
    {
        private int _last;

        public async Task<JsonNode> SendAsync(string method, JsonObject? parameters, string? session, CancellationToken stopping)
        {
            var id = ++_last;
            var command = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters ?? [] };
            if (session is not null)
            {
                command["sessionId"] = session;
            }

            await socket.SendAsync(Encoding.UTF8.GetBytes(command.ToJsonString()), WebSocketMessageType.Text, endOfMessage: true, stopping);
            var buffer = new byte[1 << 16];
            while (true)
            {
                using var message = new MemoryStream();
                WebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(buffer, stopping);
                    if (part.MessageType == WebSocketMessageType.Close)
                    {
                        throw new InvalidOperationException($"The browser closed the connection while '{method}' was awaited.");
                    }

                    message.Write(buffer, 0, part.Count);
                }
                while (!part.EndOfMessage);

                var answer = JsonNode.Parse(message.GetBuffer().AsSpan(0, (int)message.Length))!;
                if (answer["id"]?.GetValue<int>() == id)
                {
                    return answer["error"] is { } error
                        ? throw new InvalidOperationException($"The browser refused '{method}': {error["message"]?.GetValue<string>()}")
                        : answer["result"] ?? new JsonObject();
                }

                Keep(answer);
            }
        }

        private void Keep(JsonNode message)
        {
            var method = message["method"]?.GetValue<string>();
            var sent = message["params"];
            if (method == "Runtime.exceptionThrown")
            {
                var details = sent?["exceptionDetails"];
                reported.Add(details?["exception"]?["description"]?.GetValue<string>() ?? details?["text"]?.GetValue<string>() ?? "An error in the page.");
            }
            else if (method == "Runtime.consoleAPICalled" && sent?["type"]?.GetValue<string>() == "error" && sent["args"] is JsonArray arguments)
            {
                reported.Add(string.Join(' ', arguments.Select(argument => argument?["value"]?.ToString() ?? argument?["description"]?.GetValue<string>())));
            }
        }
    }

    /// <summary>
    /// Serves directories to the browser on this machine only. Every address starts with a name made for this run,
    /// so another page that happens to be open in some browser cannot guess where the book is.
    /// </summary>
    private sealed class LocalFiles(HttpListener listener, string address, Dictionary<string, string> roots) : IDisposable
    {
        private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
        {
            [".html"] = "text/html; charset=utf-8",
            [".xhtml"] = "application/xhtml+xml",
            [".css"] = "text/css; charset=utf-8",
            [".js"] = "text/javascript; charset=utf-8",
            [".json"] = "application/json",
            [".opf"] = "application/oebps-package+xml",
            [".ncx"] = "application/x-dtbncx+xml",
            [".xml"] = "application/xml",
            [".svg"] = "image/svg+xml",
            [".png"] = "image/png",
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".gif"] = "image/gif",
            [".webp"] = "image/webp",
            [".ttf"] = "font/ttf",
            [".otf"] = "font/otf",
            [".woff"] = "font/woff",
            [".woff2"] = "font/woff2",
        };

        public string Address => address;

        public static LocalFiles Start(Dictionary<string, string> roots)
        {
            for (var attempt = 0; ; attempt++)
            {
                int port;
                using (var probe = new TcpListener(IPAddress.Loopback, 0))
                {
                    probe.Start();
                    port = ((IPEndPoint)probe.LocalEndpoint).Port;
                }

                var listener = new HttpListener();
                var root = $"http://localhost:{port}/";
                listener.Prefixes.Add(root);
                try
                {
                    listener.Start();
                    return new(listener, $"{root}{Guid.NewGuid():N}/", roots);
                }
                catch (HttpListenerException) when (attempt < 5)
                {
                    listener.Close();
                }
            }
        }

        public async Task ServeAsync(CancellationToken stopping)
        {
            var prefix = new Uri(address).AbsolutePath;
            while (!stopping.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception stopped) when (stopped is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                _ = AnswerAsync(context, prefix);
            }
        }

        private async Task AnswerAsync(HttpListenerContext context, string prefix)
        {
            try
            {
                var path = Uri.UnescapeDataString(context.Request.Url!.AbsolutePath);
                var file = context.Request.HttpMethod == "GET" && path.StartsWith(prefix, StringComparison.Ordinal) ? FileFor(path[prefix.Length..]) : null;
                if (file is null)
                {
                    context.Response.StatusCode = 404;
                }
                else
                {
                    context.Response.ContentType = Types.GetValueOrDefault(Path.GetExtension(file), "application/octet-stream");
                    await using var content = File.OpenRead(file);
                    context.Response.ContentLength64 = content.Length;
                    await content.CopyToAsync(context.Response.OutputStream);
                }

                context.Response.Close();
            }
            catch (Exception gone) when (gone is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException)
            {
                context.Response.Abort();
            }
        }

        private string? FileFor(string path)
        {
            var slash = path.IndexOf('/');
            if (slash < 0 || !roots.TryGetValue(path[..slash], out var root))
            {
                return null;
            }

            var file = Path.GetFullPath(Path.Combine(root, path[(slash + 1)..]));
            return file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(file) ? file : null;
        }

        public void Dispose() => listener.Close();
    }
}
