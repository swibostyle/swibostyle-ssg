using System.Net;
using System.Reflection.Metadata;
using System.Text;

[assembly: MetadataUpdateHandler(typeof(SwiboStyle.Ssg.SitePreview))]

namespace SwiboStyle.Ssg;

/// <summary>
/// Shows what a program builds in a browser while its sources are edited: <c>dotnet run -- serve</c>.
/// </summary>
/// <remarks>
/// <para>
/// The program hands over its build as a function. Without <c>serve</c> the function runs once, as the program did before.
/// With it, the function runs again whenever a source file changes, inside the same process, and a local server shows
/// what it wrote. The pages a browser has open load themselves again after each build.
/// </para>
/// <para>
/// What is served is what the build wrote, so the preview shows the product itself. Changes to code
/// (<c>.cs</c>, <c>.razor</c>, the project file) need a new process: <c>dotnet watch run -- serve</c> starts one, or applies them in place.
/// </para>
/// </remarks>
public static class SitePreview
{
    private const string Command = "serve";
    private const int DefaultPort = 5080;
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(20);
    private static readonly string[] SkippedDirectories = ["bin", "obj", "node_modules"];
    private static readonly string[] CodeExtensions = [".cs", ".razor", ".cshtml", ".csproj", ".props", ".targets", ".slnx", ".sln"];
    private static Action? s_codeChanged;

    /// <summary>Whether the arguments of the program ask for the preview: the first one is <c>serve</c>.</summary>
    public static bool IsRequested(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args is [Command, ..];
    }

    /// <summary>
    /// Runs the build once, or, when the arguments ask for it (<see cref="IsRequested"/>), serves what it writes
    /// until the program is interrupted. End the program with <c>return await SitePreview.RunAsync(args, ...);</c>.
    /// </summary>
    /// <param name="args">
    /// The arguments of the program. <c>serve</c> starts the preview; <c>--port &lt;number&gt;</c> after it chooses the port (5080 when omitted).
    /// </param>
    /// <param name="build">
    /// Builds everything from the sources, and returns the directory or the EPUB file it wrote.
    /// It is called again for every change, so it reads its sources inside, and keeps nothing between calls.
    /// </param>
    /// <param name="watch">The directory whose changes start a build. The current directory when omitted.</param>
    /// <param name="cancellationToken">Stops the preview, as interrupting the program does.</param>
    /// <returns>The exit code of the program.</returns>
    /// <exception cref="ArgumentException">The arguments after <c>serve</c> are not understood.</exception>
    public static async Task<int> RunAsync(string[] args, Func<Task<string>> build, string? watch = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(build);
        if (!IsRequested(args))
        {
            await build();
            return 0;
        }

        var port = args switch
        {
            [_] => DefaultPort,
            [_, "--port", var number] when int.TryParse(number, out var parsed) && parsed is > 0 and < 65536 => parsed,
            _ => throw new ArgumentException("usage: serve [--port <number>]", nameof(args)),
        };

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        void Interrupted(object? sender, ConsoleCancelEventArgs pressed)
        {
            pressed.Cancel = true;
            stopping.Cancel();
        }

        Console.CancelKeyPress += Interrupted;
        try
        {
            await ServeAsync(build, port, Path.GetFullPath(watch ?? Directory.GetCurrentDirectory()), Console.Out, stopping.Token);
        }
        finally
        {
            Console.CancelKeyPress -= Interrupted;
        }

        return 0;
    }

    /// <summary>Called by the runtime after a hot reload has changed the code of the running program.</summary>
    internal static void UpdateApplication(Type[]? updatedTypes) => s_codeChanged?.Invoke();

    /// <summary>Whether a change to a file starts a build: not below a directory of build products or one whose name starts with a dot, and not the output.</summary>
    private static bool Matters(string watched, string file, string? output)
    {
        if (output is not null && (file == output || file.StartsWith(output + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            return false;
        }

        var directories = Path.GetRelativePath(watched, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[..^1];
        return !directories.Any(directory => directory.StartsWith('.') || SkippedDirectories.Contains(directory, StringComparer.OrdinalIgnoreCase));
    }

    private static async Task ServeAsync(Func<Task<string>> build, int port, string watched, TextWriter log, CancellationToken stopping)
    {
        var session = new PreviewSession(build, log);
        await session.RebuildAsync();

        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();

        using var quiet = new Timer(_ => _ = session.RebuildAsync());
        void Changed(string file)
        {
            if (Directory.Exists(file)
                || !Matters(watched, file, session.OutputLocation)
                || (session.OutputLocation is null && session.IsBuilding))
            {
                return;
            }

            if (CodeExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                if (Environment.GetEnvironmentVariable("DOTNET_WATCH") != "1")
                {
                    log.WriteLine($"{Path.GetRelativePath(watched, file)} changed. Code needs a new process: stop and start again, or use 'dotnet watch run -- serve'.");
                }

                return;
            }

            quiet.Change(Quiet, Timeout.InfiniteTimeSpan);
        }

        using var watcher = new FileSystemWatcher(watched)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        watcher.Changed += (_, change) => Changed(change.FullPath);
        watcher.Created += (_, change) => Changed(change.FullPath);
        watcher.Deleted += (_, change) => Changed(change.FullPath);
        watcher.Renamed += (_, change) =>
        {
            Changed(change.OldFullPath);
            Changed(change.FullPath);
        };
        watcher.EnableRaisingEvents = true;
        s_codeChanged = () => quiet.Change(Quiet, Timeout.InfiniteTimeSpan);

        log.WriteLine($"Preview at http://localhost:{port}/ (watching {watched}; Ctrl+C stops it)");
        using var stop = stopping.Register(listener.Stop);
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception error) when (error is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    break;
                }

                _ = AnswerAsync(session, context, stopping);
            }
        }
        finally
        {
            s_codeChanged = null;
        }
    }

    private static async Task AnswerAsync(PreviewSession session, HttpListenerContext context, CancellationToken stopping)
    {
        var response = context.Response;
        try
        {
            response.Headers["Access-Control-Allow-Origin"] = "*";
            response.Headers["Cache-Control"] = "no-store";
            var path = Uri.UnescapeDataString(context.Request.Url!.AbsolutePath);
            if (path == PreviewSession.EventsPath)
            {
                await SendEventsAsync(session, response, stopping);
                return;
            }

            var answer = await session.RespondAsync(path);
            response.StatusCode = answer.Status;
            if (answer.Location is not null)
            {
                response.RedirectLocation = answer.Location;
            }

            response.ContentType = answer.ContentType;
            response.ContentLength64 = answer.Body.Length;
            if (context.Request.HttpMethod != "HEAD")
            {
                await response.OutputStream.WriteAsync(answer.Body, stopping);
            }
        }
        catch (Exception error) when (error is HttpListenerException or IOException or OperationCanceledException or ObjectDisposedException)
        {
        }
        finally
        {
            try
            {
                response.Close();
            }
            catch (Exception error) when (error is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }
    }

    /// <summary>Tells a page the version of the build that is served, now and after every build, until the browser leaves.</summary>
    private static async Task SendEventsAsync(PreviewSession session, HttpListenerResponse response, CancellationToken stopping)
    {
        response.ContentType = "text/event-stream";
        response.SendChunked = true;
        while (true)
        {
            var version = session.Version;
            await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes($"data: {version}\n\n"), stopping);
            await response.OutputStream.FlushAsync(stopping);
            while (true)
            {
                try
                {
                    await session.WaitForChangeAsync(version, stopping).WaitAsync(Heartbeat, stopping);
                    break;
                }
                catch (TimeoutException)
                {
                    await response.OutputStream.WriteAsync(": waiting\n\n"u8.ToArray(), stopping);
                    await response.OutputStream.FlushAsync(stopping);
                }
            }
        }
    }
}
