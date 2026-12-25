namespace PoeRedux.Services;

/// <summary>
/// Reads lists for the panels. Opening the game file takes longer than reading a list, so lists that are asked for while
/// it is open share that opening. The OO rules are in docs/product/requirements.md.
/// </summary>
public static class GameLists
{
    private sealed record Request(Action<LibBundle3.Index> Read, Action<Exception> Fail, Action Finish);

    /// <summary>One opening. The time is in it because an open index does not see an update of the file.</summary>
    private sealed class Opening(string path, DateTime modified)
    {
        public string Path => path;
        public Queue<Request> Waiting { get; } = new();
        public bool IsFor(string file, DateTime time) => file == path && time == modified;
    }

    private static readonly Lock Gate = new();
    private static readonly List<Opening> Open = [];

    /// <summary>
    /// When the file was changed, or the earliest time when Windows does not say, such as for a drive that was just removed.
    /// Reading the file then gives the error, which the panel shows.
    /// </summary>
    public static DateTime TimeOf(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    // Openings that wait until this thread has asked for all it needs, or null.
    [ThreadStatic]
    private static List<Opening>? _held;

    /// <summary>
    /// Runs <paramref name="ask"/>, which asks for several lists on this thread, and opens the file only after it. Otherwise
    /// a small file could be read and closed before the next list is asked for (OO-1).
    /// </summary>
    public static void Together(Action ask)
    {
        if (_held is not null)
        {
            ask();
            return;
        }
        var held = _held = [];
        try
        {
            ask();
        }
        finally
        {
            _held = null;
            foreach (var opening in held)
                Start(opening);
        }
    }

    private static void Start(Opening opening) => _ = Task.Run(() => Run(opening));

    /// <summary>Called with the path before each opening. Tests count them.</summary>
    internal static Action<string>? BeforeOpening;

    /// <summary>
    /// Runs <paramref name="read"/> on the game file, which is only read and may be in use by the game. Reads of one opening
    /// run one after another. When the last of them ends, the file is closed already (OO-2). An error goes only to its own
    /// caller (OO-3), but all of them get one from the opening.
    /// </summary>
    internal static Task<T> ReadAsync<T>(string path, Func<LibBundle3.Index, T> read)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        T result = default!;
        Exception? error = null;
        var request = new Request(
            index =>
            {
                try { result = read(index); }
                catch (Exception e) { error = e; }
            },
            e => error = e,
            () =>
            {
                if (error is not null) done.SetException(error);
                else done.SetResult(result);
            });

        var modified = TimeOf(path);
        lock (Gate)
        {
            if (Open.Find(o => o.IsFor(path, modified)) is { } open)
            {
                open.Waiting.Enqueue(request);
                return done.Task;
            }
            var opening = new Opening(path, modified);
            opening.Waiting.Enqueue(request);
            Open.Add(opening);
            if (_held is not null)
                _held.Add(opening);
            else
                Start(opening);
        }
        return done.Task;
    }

    private static void Run(Opening opening)
    {
        Request? last = null;
        try
        {
            BeforeOpening?.Invoke(opening.Path);
            GameIndex.ReadOnly(opening.Path, index =>
            {
                while (Next(opening) is { } request)
                {
                    // Not the last one, so its list can be shown now.
                    last?.Finish();
                    last = request;
                    request.Read(index);
                }
                return true;
            });
        }
        catch (Exception e)
        {
            // The file could not be opened. A read keeps its own error.
            while (Next(opening) is { } request)
            {
                request.Fail(e);
                request.Finish();
            }
        }
        last?.Finish();
    }

    private static Request? Next(Opening opening)
    {
        lock (Gate)
        {
            if (opening.Waiting.TryDequeue(out var request))
                return request;
            // From here on a new request opens the file again.
            Open.Remove(opening);
            return null;
        }
    }
}
