using PoeRedux.Models;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>How a run ended, as its log says.</summary>
public enum RunEnd
{
    Done,
    Warnings,
    Failed,
    /// <summary>The player stopped it.</summary>
    Stopped,
    /// <summary>The log ends in the middle: the app or the PC went off.</summary>
    NotFinished,
}

/// <summary>One log in the list of what ran. The LW rules are in docs/product/logs-and-crashes.md.</summary>
/// <param name="Name">The name of the file.</param>
/// <param name="Action">What ran, such as "apply", or "crash" for an error that closed the app.</param>
/// <param name="About">The game, or for an update the version.</param>
/// <param name="End">How it ended, or null when the log does not say, as one from an older version (LW-3).</param>
public sealed record LoggedRun(string Name, DateTime When, string Action, string About, RunEnd? End);

/// <summary>
/// A plain-text record of one apply or restore, in %LOCALAPPDATA%\PoeRedux\Logs. Attach it to a bug report.
/// The newest <see cref="Keep"/> logs of runs are kept, and as many others. The TL rules are in docs/product/parts.
/// </summary>
public sealed partial class RunLog : IDisposable
{
    private const int Keep = 20;

    /// <summary>The log of a process that was still there after its window was closed.</summary>
    public const string StayedAction = "stayed";

    public static string LogDirectory { get; set => field = AppFolder.Check(value); } = Path.Combine(AppFolder.Real, "Logs");

    // Left by a crash until the next start said so. It holds the action of the run that was cut off, or nothing.
    private static string CrashMark => Path.Combine(LogDirectory, "crash.unread");

    private static RunLog? _run;

    private readonly StreamWriter? _writer;
    private readonly string _action;
    private readonly object _lock = new();

    private RunLog(StreamWriter? writer, string action) => (_writer, _action) = (writer, action);

    /// <summary>Starts a log. Logging never stops an apply: if the file cannot be written, lines are dropped.</summary>
    public static RunLog Start(string action, string game)
    {
        var name = $"{DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)} {action} {game}.log";
        var path = Path.Combine(LogDirectory, name);
        StreamWriter? writer = null;
        try
        {
            Directory.CreateDirectory(LogDirectory);
            writer = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = true };
            // Apart, so that crashes and searches do not push out the runs (TL-7).
            foreach (var logs in Directory.GetFiles(LogDirectory, "*.log").GroupBy(l => IsRun(Path.GetFileName(l))))
                foreach (var old in logs.Order(StringComparer.Ordinal).SkipLast(Keep))
                    File.Delete(old);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        var log = new RunLog(writer, action);
        if (IsRun(name))
            _run = log;
        log.Line($"PoE Redux {GitHubUpdateChecker.GetCurrentVersion()}, {System.Environment.OSVersion.VersionString}, {action}, {game}");
        if (Ending.Contains(action))
            log.Line(Promise);
        return log;
    }

    // What the player starts. Each of these must call End: a log with the promise and without the end counts as cut off.
    private static readonly string[] Ending = ["apply", "restore", "try", "repair", "check", "remove", "update"];
    private const string Promise = "The last line says how this ended.";
    private bool _ended;

    [GeneratedRegex(@"^(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d) (\S+) (.+)\.log$")]
    private static partial Regex NameParts();

    [GeneratedRegex(@"^\d\d:\d\d:\d\d\.\d{3} ended: (\w+)$")]
    private static partial Regex EndLine();

    /// <summary>Notes how the run ended (LW-3). Only the first call counts.</summary>
    public void End(RunEnd end)
    {
        if (_ended)
            return;
        _ended = true;
        Write($"ended: {end}", toDisk: true);
    }

    /// <summary>What ran, the newest first (LW-2). Logs that cannot be read are left out.</summary>
    public static IReadOnlyList<LoggedRun> Recent()
    {
        var runs = new List<LoggedRun>();
        try
        {
            // The names start with the time.
            foreach (var name in Directory.GetFiles(LogDirectory, "*.log").Select(l => Path.GetFileName(l)).OrderDescending(StringComparer.Ordinal))
            {
                if (NameParts().Match(name) is not { Success: true, Groups: var parts } || !(parts[2].Value == "crash" || Ending.Contains(parts[2].Value))
                    || !DateTime.TryParseExact(parts[1].Value, "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)
                    || Read(name) is not { } lines)
                    continue;
                runs.Add(new LoggedRun(name, when, parts[2].Value, parts[3].Value, parts[2].Value == "crash" ? RunEnd.Failed : EndOf(lines)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return runs;
    }

    private static RunEnd? EndOf(IReadOnlyList<string> lines)
    {
        if (!lines.Take(2).Any(l => l.EndsWith(" " + Promise, StringComparison.Ordinal)))
            return null;
        foreach (var line in lines.Reverse())
            if (EndLine().Match(line) is { Success: true } said && Enum.TryParse<RunEnd>(said.Groups[1].Value, out var end))
                return end;
        return RunEnd.NotFinished;
    }

    /// <summary>The lines of the log with this name, or null when it cannot be read.</summary>
    public static IReadOnlyList<string>? Read(string name)
    {
        try
        {
            using var file = new FileStream(Path.Combine(LogDirectory, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            return reader.ReadToEnd().TrimEnd().Split(["\r\n", "\n"], StringSplitOptions.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsRun(string name) =>
        name.Contains(" apply ", StringComparison.Ordinal) || name.Contains(" restore ", StringComparison.Ordinal);

    /// <summary>
    /// The newest log of a run of <paramref name="game"/>, and one each of a crash and of a process that stayed after it, for a <see cref="ProblemReport"/>.
    /// Logs that cannot be read are left out.
    /// </summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<string> Lines)> ForReport(PoeGame game)
    {
        var logs = new List<(string, IReadOnlyList<string>)>();
        try
        {
            // The names start with the time.
            var names = Directory.GetFiles(LogDirectory, "*.log").Select(l => Path.GetFileName(l)).Order(StringComparer.Ordinal).ToList();
            var run = names.FindLast(n => IsRun(n) && n.EndsWith($" {game}.log", StringComparison.Ordinal));
            string? Later(string action) =>
                names.FindLast(n => n.EndsWith($" {action} app.log", StringComparison.Ordinal)) is { } found && string.CompareOrdinal(found, run) >= 0 ? found : null;
            foreach (var name in new[] { run, Later("crash"), Later(StayedAction) }.OfType<string>())
            {
                if (Read(name) is { } lines)
                    logs.Add((name, lines));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return logs;
    }

    public void Line(string text) => Write(text, toDisk: false);

    private void Write(string text, bool toDisk)
    {
        lock (_lock)
        {
            try
            {
                _writer?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");
                if (toDisk)
                    (_writer?.BaseStream as FileStream)?.Flush(flushToDisk: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException) { }
        }
    }

    /// <summary>Notes that a stage starts. The line survives a power cut, so the last one shows how far the run came (TL-2).</summary>
    public void Stage(string text) => Write("stage: " + text, toDisk: true);

    /// <summary>Passes progress on to <paramref name="next"/>, and notes each stage when it starts.</summary>
    public IProgress<PatchProgress> Stages(IProgress<PatchProgress> next) => new StageProgress(this, next);

    /// <summary>
    /// Writes the error that ends the app to a log of its own, and leaves a mark for the next start (TL-4). Never throws.
    /// </summary>
    public static void Crash(object error)
    {
        try
        {
            var run = _run;
            using (var log = Start("crash", "app"))
            {
                if (run is not null)
                    log.Line($"during: {run._action}");
                log.Write($"error: {error}", toDisk: true);
            }
            run?.Write("The app closed because of an error. The crash log has it.", toDisk: true);
            File.WriteAllText(CrashMark, run?._action ?? "");
        }
        catch (Exception) { /* the app is ending already, and the first error is the one that matters */ }
    }

    /// <summary>What to tell the user about a crash that no start mentioned yet, or null (TL-5, TL-6).</summary>
    public static Phrase? UnreadCrash()
    {
        try
        {
            return !File.Exists(CrashMark) ? null
                : T("PoeRedux closed because of an error last time. The log is in the Logs folder.")
                    + (File.ReadAllText(CrashMark).Length > 0 ? " " + T("Apply again, or restore the originals.") : Empty);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The user was told about the crash.</summary>
    public static void CrashWasRead()
    {
        try { File.Delete(CrashMark); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* told again next time */ }
    }

    public void Dispose()
    {
        if (_run == this)
            _run = null;
        lock (_lock)
        {
            try { _writer?.Dispose(); }
            catch (IOException) { }
        }
    }

    // Worker threads report too.
    private sealed class StageProgress(RunLog log, IProgress<PatchProgress> next) : IProgress<PatchProgress>
    {
        private int _last = -1;

        public void Report(PatchProgress value)
        {
            if (Interlocked.Exchange(ref _last, (int)value.Stage) != (int)value.Stage)
                log.Stage(value.Stage switch
                {
                    PatchStage.Preparing => "looking for the files to change",
                    PatchStage.Patching => $"checking {value.Total} files",
                    PatchStage.Writing => $"writing {value.Total} files",
                    _ => "saving the index",
                });
            next.Report(value);
        }
    }
}
