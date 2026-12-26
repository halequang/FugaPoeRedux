using PoeRedux.Services;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PoeRedux;

/// <summary>
/// Ends a process that is still there although its window is closed: it would keep the next start from opening. Nobody knows
/// yet what holds it, so it first writes down what can be seen. The EW rules are in docs/product/parts.
/// </summary>
public static partial class LeftBehind
{
    /// <summary>What the log of it is called.</summary>
    public const string LogAction = RunLog.StayedAction;

    /// <summary>How long a process may take to end. It is normally gone within half a second.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>How long the log may take.</summary>
    private static readonly TimeSpan LogTime = TimeSpan.FromSeconds(5);

    private static volatile string _reached = "the window is closed";

    /// <summary>Notes how far the end of the app came, for the log.</summary>
    public static void Reached(string step) => _reached = step;

    /// <summary>Call it from the thread of the window, once that is closed.</summary>
    /// <param name="writes">Whether a run still changes files. It is never ended then (EW-2).</param>
    /// <param name="logs">Whether to leave a log. Not after the player removed PoeRedux's files (EW-4).</param>
    /// <param name="end">Ends the process at once.</param>
    public static void Watch(Func<bool> writes, bool logs, Action end) => Watch(writes, logs, end, Patience, LogTime);

    /// <summary>The same with other times, for the tests.</summary>
    public static void Watch(Func<bool> writes, bool logs, Action end, TimeSpan patience, TimeSpan logTime)
    {
        var window = OperatingSystem.IsWindows() ? GetCurrentThreadId() : 0;
        var (due, written) = (new ManualResetEventSlim(), new ManualResetEventSlim());
        // Both start now, as a process that hangs may not get a new thread any more. In the background, so that they do not
        // keep the process themselves.
        if (logs)
            Start("log of a process that stayed", () =>
            {
                due.Wait();
                WriteLog(window);
                written.Set();
            });
        Start("end of a process that stayed", () =>
        {
            do
                Thread.Sleep(patience);
            while (writes());
            due.Set();
            // Whatever holds the process may hold the log too.
            if (logs)
                written.Wait(logTime);
            end();
        });
    }

    private static void Start(string name, Action work) => new Thread(() => work()) { IsBackground = true, Name = name }.Start();

    /// <summary>Ends this process without asking anything in it, as what holds it could hold that too.</summary>
    public static void EndNow(int exitCode)
    {
        using var process = Process.GetCurrentProcess();
        if (OperatingSystem.IsWindows())
            TerminateProcess(process.Handle, (uint)exitCode);
        process.Kill();
    }

    // Names of files only, no folders: they can hold the name of the user.
    private static void WriteLog(uint window)
    {
        try
        {
            using var log = RunLog.Start(LogAction, "app");
            log.Line($"The window was closed, but the process was still there. PoeRedux ended it. It came to: {_reached}.");
            using var process = Process.GetCurrentProcess();
            foreach (ProcessThread thread in process.Threads)
                log.Line("thread " + About(thread, window));
            // Drivers and other programs load their own files into the process.
            log.Line("loaded: " + string.Join(", ", process.Modules.Cast<ProcessModule>().Select(m => m.ModuleName).Order(StringComparer.OrdinalIgnoreCase)));
        }
        catch (Exception) { /* the process ends anyway, and what was written stays */ }
    }

    private static string About(ProcessThread thread, uint window)
    {
        var text = thread.Id + (thread.Id == window ? " (window)" : "");
        try
        {
            text += $": {thread.ThreadState}";
            if (thread.ThreadState == System.Diagnostics.ThreadState.Wait)
                text += $" {thread.WaitReason}";
            return text + $", {thread.TotalProcessorTime.TotalMilliseconds:0} ms";
        }
        catch (Exception) { return text; } // it ended meanwhile, or this system does not tell
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(nint process, uint exitCode);
}
