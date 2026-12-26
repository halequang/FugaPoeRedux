using PoeRedux.Services;
using System.Diagnostics;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>
/// Starts the release exe as a player does: trimming faults show only there. The SX rules are in docs/product/parts.
/// The exe knows no other folder than %LOCALAPPDATA%\PoeRedux, so these run only on the PC that GitHub makes for one check (SX-5).
/// </summary>
public abstract class ReleaseExe : IDisposable
{
    private const string Title = "PoE Redux · FunGaming VN";

    /// <summary>The job in check.yml sets it to the exe that it built.</summary>
    protected static readonly string? Exe = System.Environment.GetEnvironmentVariable("POEREDUX_RELEASE_EXE");

    private static string Logs => Path.Combine(AppFolder.Real, "Logs");
    protected static string Settings => Path.Combine(AppFolder.Real, "settings.json");

    private readonly List<Process> _started = [];
    private bool _ownsFolder;

    // Called first by every test. Nothing of a person may be touched, so a folder that is there already stops it.
    protected void Prepare()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && Exe is not null, "Only the job of the release exe on GitHub runs this.");
        Assert.Equal("true", System.Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.True(File.Exists(Exe), "No such file: " + Exe);
        Assert.False(Directory.Exists(AppFolder.Real), "This PC has a PoeRedux folder: " + AppFolder.Real);
        Directory.CreateDirectory(AppFolder.Real);
        _ownsFolder = true;
    }

    public virtual void Dispose()
    {
        GC.SuppressFinalize(this);
        foreach (var process in _started)
        {
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit();
            }
            process.Dispose();
        }
        if (_ownsFolder)
            Directory.Delete(AppFolder.Real, true);
    }

    protected Process Start(params string[] arguments)
    {
        var process = Process.Start(new ProcessStartInfo(Exe!, arguments) { UseShellExecute = false })!;
        _started.Add(process);
        return process;
    }

    /// <summary>Waits until <paramref name="process"/> shows its window.</summary>
    protected static void WaitForWindow(Process process)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            Assert.False(process.HasExited, "The exe ended before it showed a window. " + Said());
            process.Refresh();
            if (process.MainWindowHandle != 0 && process.MainWindowTitle == Title)
                return;
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"No window after a minute, only \"{process.MainWindowTitle}\". " + Said());
            Thread.Sleep(100);
        }
    }

    protected static void Close(Process process)
    {
        Assert.True(process.CloseMainWindow());
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(15)), "The window was closed, but the process is still there. " + Said());
        Assert.Equal(0, process.ExitCode);
    }

    protected static string[] LogFiles() => Directory.Exists(Logs) ? Directory.GetFiles(Logs) : [];

    // What the exe wrote down, for the message of a test that fails.
    protected static string Said() => string.Join("\n", LogFiles().Select(f => Path.GetFileName(f) + ":\n" + ReadOpen(f)));

    // The exe may still write to it.
    protected static string ReadOpen(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    protected static void NoCrash() => Assert.False(LogFiles().Any(f => Path.GetFileName(f) is var name && (name.Contains(" crash ", StringComparison.Ordinal)
        || name.Contains($" {LeftBehind.LogAction} ", StringComparison.Ordinal))), Said()); // a process that stayed ends by itself, and must not pass for that (EW-6)
}
