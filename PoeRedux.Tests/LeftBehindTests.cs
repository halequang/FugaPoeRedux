using PoeRedux.Models;
using PoeRedux.Services;
using System.Diagnostics;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The EW rules in docs/product/parts, about a process that stays after its window was closed.</summary>
public sealed class LeftBehindTests : IDisposable
{
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(50), Long = TimeSpan.FromSeconds(30);

    private readonly string _logs = RunLog.LogDirectory;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-stayed");

    public LeftBehindTests() => RunLog.LogDirectory = _folder.FullName;

    public void Dispose()
    {
        RunLog.LogDirectory = _logs;
        _folder.Delete(true);
    }

    private FileInfo[] Logs => _folder.GetFiles($"* {LeftBehind.LogAction} app.log");

    [Fact]
    public void It_writes_a_log_and_then_ends() // EW-1, EW-3
    {
        using var ended = new ManualResetEventSlim();
        var logsAtTheEnd = 0;
        LeftBehind.Watch(() => false, logs: true, () => { logsAtTheEnd = Logs.Length; ended.Set(); }, Soon, Long);

        Assert.True(ended.Wait(Long, TestContext.Current.CancellationToken));
        Assert.Equal(1, logsAtTheEnd);
        var text = File.ReadAllText(Logs[0].FullName);
        Assert.Contains("It came to: ", text);
        Assert.Contains(" thread ", text);
        Assert.Contains(" loaded: ", text);
        var user = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        Assert.DoesNotContain(user, text);
    }

    [Fact]
    public void It_waits_for_a_run_that_changes_files() // EW-2
    {
        using var ended = new ManualResetEventSlim();
        using var asked = new CountdownEvent(3);
        var writes = true;
        LeftBehind.Watch(() =>
        {
            if (!asked.IsSet)
                asked.Signal();
            return Volatile.Read(ref writes);
        }, logs: true, ended.Set, Soon, Long);

        Assert.True(asked.Wait(Long, TestContext.Current.CancellationToken));
        Assert.False(ended.IsSet);
        Assert.Empty(Logs);
        Volatile.Write(ref writes, false);
        Assert.True(ended.Wait(Long, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Removed_files_do_not_come_back_as_a_log() // EW-4
    {
        using var ended = new ManualResetEventSlim();
        LeftBehind.Watch(() => false, logs: false, ended.Set, Soon, Long);

        Assert.True(ended.Wait(Long, TestContext.Current.CancellationToken));
        Assert.Empty(_folder.GetFiles());
    }

    [Fact]
    public void Only_a_report_shows_the_log() // EW-5
    {
        void Add(string name) => File.WriteAllText(Path.Combine(_folder.FullName, name), "line");
        Add("2026-01-01_00-00-00 stayed app.log");
        Add("2026-01-02_00-00-00 apply PoE1.log");
        Assert.Single(RunLog.ForReport(PoeGame.PoE1));

        Add("2026-01-03_00-00-00 stayed app.log");

        Assert.Equal(["2026-01-02_00-00-00 apply PoE1.log", "2026-01-03_00-00-00 stayed app.log"], RunLog.ForReport(PoeGame.PoE1).Select(l => l.Name));
        Assert.DoesNotContain(RunLog.Recent(), r => r.Action == LeftBehind.LogAction);
    }

    [Theory]
    [InlineData("--hang", "the window is closed")]
    [InlineData("--stay", "the end of the program")]
    public void A_real_window_that_hangs_ends_itself(string fault, string reached) // EW-1, EW-3
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && System.Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true", "It opens a window, so only on GitHub.");
        var exe = Path.Combine(AppContext.BaseDirectory, "PoeRedux.exe");
        Assert.True(File.Exists(exe), exe);
        using var process = Process.Start(new ProcessStartInfo(exe, ["--data", _folder.FullName, fault]) { UseShellExecute = false })!;
        try
        {
            var watch = Stopwatch.StartNew();
            while (process.MainWindowHandle == 0 && !process.HasExited && watch.Elapsed < Long)
            {
                Thread.Sleep(100);
                process.Refresh();
            }
            Assert.True(process.CloseMainWindow());

            // It hangs, as it was told to.
            Assert.False(process.WaitForExit(TimeSpan.FromSeconds(5)));
            Assert.True(process.WaitForExit(Long));
            Assert.Equal(0, process.ExitCode);
            var log = File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(_folder.FullName, "logs"), "* stayed app.log")));
            TestContext.Current.TestOutputHelper?.WriteLine(log);
            Assert.Contains($"It came to: {reached}.", log);
            Assert.Contains(" (window)", log);
            Assert.Contains("loaded: ", log);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill();
            process.WaitForExit();
        }
    }
}
