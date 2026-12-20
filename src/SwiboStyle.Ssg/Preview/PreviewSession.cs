using System.Diagnostics;
using System.Text;

namespace SwiboStyle.Ssg;

/// <summary>
/// The state of a preview: what the last build wrote, or why it failed, and a version that changes with every build
/// so that the pages a browser shows know when to load themselves again.
/// </summary>
internal sealed class PreviewSession(Func<Task<string>> build, TextWriter log)
{
    public const string EventsPath = "/__preview/events";
    private static readonly TimeSpan Settling = TimeSpan.FromMilliseconds(300);

    private readonly string _run = Guid.NewGuid().ToString("N")[..8];
    private readonly SemaphoreSlim _building = new(1, 1);
    private readonly Lock _state = new();
    private PreviewOutput? _output;
    private Exception? _error;
    private int _builds;
    private long _ended;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Names the build whose result is served now. It differs between builds, and between runs of the program.</summary>
    public string Version => $"{_run}-{Volatile.Read(ref _builds)}";

    /// <summary>The full path of what the last successful build wrote.</summary>
    public string? OutputLocation => _output?.Location;

    /// <summary>
    /// Whether a build is running, or ended a moment ago. Until a build has succeeded, nothing says where the output is,
    /// so the changes seen meanwhile are taken to be the build's own.
    /// </summary>
    public bool IsBuilding => _building.CurrentCount == 0 || Stopwatch.GetElapsedTime(Volatile.Read(ref _ended)) < Settling;

    /// <summary>Runs the build, and serves what it wrote from then on. A build that throws is shown in place of every page.</summary>
    /// <returns>Whether the build succeeded.</returns>
    public async Task<bool> RebuildAsync()
    {
        await _building.WaitAsync();
        try
        {
            var watch = Stopwatch.StartNew();
            try
            {
                _output = PreviewOutput.Load(await build());
                _error = null;
                log.WriteLine($"Built in {watch.ElapsedMilliseconds} ms.");
            }
            catch (Exception error)
            {
                _error = error;
                log.WriteLine($"The build failed: {error.Message}");
            }

            TaskCompletionSource changed;
            lock (_state)
            {
                Interlocked.Increment(ref _builds);
                changed = _changed;
                _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            changed.SetResult();
            Volatile.Write(ref _ended, Stopwatch.GetTimestamp());
            return _error is null;
        }
        finally
        {
            _building.Release();
        }
    }

    /// <summary>Answers the request for a path, waiting for a build that is running.</summary>
    /// <param name="path">The path of the request, which starts with <c>/</c> and is already decoded.</param>
    public async Task<PreviewResponse> RespondAsync(string path)
    {
        await _building.WaitAsync();
        try
        {
            var response = _error is not null ? PreviewOutput.Failure(_error) : _output!.Find(path);
            var isXml = response.ContentType.StartsWith("application/xhtml+xml", StringComparison.Ordinal);
            return isXml || response.ContentType.StartsWith("text/html", StringComparison.Ordinal)
                ? response with { Body = WithReload(response.Body, isXml) }
                : response;
        }
        finally
        {
            _building.Release();
        }
    }

    /// <summary>Completes when the served build is no longer <paramref name="seen"/>.</summary>
    public Task WaitForChangeAsync(string seen, CancellationToken cancellation)
    {
        lock (_state)
        {
            return seen == Version ? _changed.Task.WaitAsync(cancellation) : Task.CompletedTask;
        }
    }

    /// <summary>
    /// Adds the script that loads the page again after the next build. It is written so that it is also
    /// well-formed XML, for the pages of a book, and goes inside the root element: at the end of the body,
    /// or of the document when the body has no end tag. An XML document with neither is left as it is.
    /// </summary>
    private byte[] WithReload(byte[] document, bool isXml)
    {
        var script =
            $$"""
            <script>
            //<![CDATA[
            (function () {
              var seen = "{{Version}}";
              new EventSource("{{EventsPath}}").onmessage = function (message) {
                if (message.data !== seen) { location.reload(); }
              };
            })();
            //]]>
            </script>
            """;
        var text = Encoding.UTF8.GetString(document);
        var end = text.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (end < 0)
        {
            end = text.LastIndexOf("</html>", StringComparison.OrdinalIgnoreCase);
        }

        if (end < 0 && isXml)
        {
            return document;
        }

        return Encoding.UTF8.GetBytes(end < 0 ? text + script : text.Insert(end, script));
    }
}
