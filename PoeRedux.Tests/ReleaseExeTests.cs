using PoeRedux.Models;
using PoeRedux.Services;
using System.Diagnostics;
using System.Text;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>
/// Starts the release exe as a player does: trimming faults show only there. The SX rules are in docs/product/parts.
/// The exe knows no other folder than %LOCALAPPDATA%\PoeRedux, so these run only on the PC that GitHub makes for one check (SX-5).
/// </summary>
public sealed class ReleaseExeTests : IDisposable
{
    private const string Title = "PoE Redux · FunGaming VN", Monster = "metadata/monsters/monster.ot";

    /// <summary>The job in check.yml sets it to the exe that it built.</summary>
    private static readonly string? Exe = System.Environment.GetEnvironmentVariable("POEREDUX_RELEASE_EXE");

    private static string Logs => Path.Combine(AppFolder.Real, "Logs");
    private static string Settings => Path.Combine(AppFolder.Real, "settings.json");

    private readonly List<Process> _started = [];
    private bool _ownsFolder;

    // Called first by every test. Nothing of a person may be touched, so a folder that is there already stops it.
    private void Prepare()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && Exe is not null, "Only the job of the release exe on GitHub runs this.");
        Assert.Equal("true", System.Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.True(File.Exists(Exe), "No such file: " + Exe);
        Assert.False(Directory.Exists(AppFolder.Real), "This PC has a PoeRedux folder: " + AppFolder.Real);
        Directory.CreateDirectory(AppFolder.Real);
        _ownsFolder = true;
    }

    public void Dispose()
    {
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

    private Process Start(params string[] arguments)
    {
        var process = Process.Start(new ProcessStartInfo(Exe!, arguments) { UseShellExecute = false })!;
        _started.Add(process);
        return process;
    }

    /// <summary>Waits until <paramref name="process"/> shows its window.</summary>
    private static void WaitForWindow(Process process)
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

    private static void Close(Process process)
    {
        Assert.True(process.CloseMainWindow());
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(15)), "The window was closed, but the process is still there. " + Said());
        Assert.Equal(0, process.ExitCode);
    }

    private static string[] LogFiles() => Directory.Exists(Logs) ? Directory.GetFiles(Logs) : [];

    // What the exe wrote down, for the message of a test that fails.
    private static string Said() => string.Join("\n", LogFiles().Select(f => Path.GetFileName(f) + ":\n" + ReadOpen(f)));

    // The exe may still write to it.
    private static string ReadOpen(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    private static void NoCrash() => Assert.False(LogFiles().Any(f => Path.GetFileName(f) is var name && (name.Contains(" crash ", StringComparison.Ordinal)
        || name.Contains($" {LeftBehind.LogAction} ", StringComparison.Ordinal))), Said()); // a process that stayed ends by itself, and must not pass for that (EW-6)

    [Fact]
    public void It_opens_its_window_and_ends_when_that_is_closed() // SX-1
    {
        Prepare();
        // Several times: a process that stayed after its window was closed was seen only now and then.
        for (var round = 0; round < 5; round++)
        {
            var process = Start();
            WaitForWindow(process);
            // Later rounds close it sooner, while it still looks for games.
            Thread.Sleep(TimeSpan.FromSeconds(Math.Max(0, 3 - round)));
            Close(process);
            NoCrash();
        }
        Assert.True(File.Exists(Settings));
    }

    [Fact]
    public void A_second_start_ends_and_leaves_the_first() // SX-2
    {
        Prepare();
        var first = Start();
        WaitForWindow(first);

        var second = Start();

        Assert.True(second.WaitForExit(TimeSpan.FromSeconds(20)), "The second one did not end.");
        Assert.Equal(0, second.ExitCode);
        Assert.False(first.HasExited);
        Close(first);
        NoCrash();
    }

    [Fact]
    public void Damaged_settings_do_not_stop_it() // SX-3
    {
        Prepare();
        const string damaged = "{ \"version\": 2, \"games\": ";
        File.WriteAllText(Settings, damaged);

        var process = Start();
        WaitForWindow(process);

        Assert.Equal(damaged, File.ReadAllText(Settings + ".unreadable"));
        Close(process);
        NoCrash();
    }

    [Fact]
    public void The_app_would_accept_this_release() // RR-4
    {
        Prepare();
        var version = FileVersionInfo.GetVersionInfo(Exe!).ProductVersion!.Split('+')[0];

        Assert.Equal($"PoeRedux-v{version}-win-x64.exe", Path.GetFileName(Exe)); // the only name that the app installs
        var notes = ReleaseNotes.Of(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Exe)!, "notes.md")))!;
        Assert.Contains("• Rehearsal: This line must reach the notes.", notes);
        Assert.DoesNotContain("Run the executable", notes); // only what is new, not how to install
    }

    [Theory, InlineData(false), InlineData(true)]
    public void It_applies_a_patch_with_the_real_Oodle(bool archive) // SX-4
    {
        Prepare();
        const string text = "Stats\r\n{\r\n\titem_drop_slots = 1\r\n}\r\n";
        var before = TestGame.AsArchive;
        TestGame.AsArchive = archive;
        try
        {
            using var game = new TestGame(new Dictionary<string, byte[]> { [Monster] = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)] });
            AppSettings.FilePath = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "settings.json");
            var settings = new AppSettings { Game = PoeGame.PoE1 };
            settings.For(PoeGame.PoE1).Path = game.IndexPath;
            settings.For(PoeGame.PoE1).Selected = ["monster-hp"];
            settings.Save();
            File.Copy(AppSettings.FilePath, Settings);

            var process = Start(StartArguments.Apply, "poe1");

            // It closes by itself after a success, and stays open with the reason after an error.
            Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)), "The Apply did not end. " + Said());
            Assert.Equal(0, process.ExitCode);
            Assert.Contains("\tbase_maximum_life = 1\r\n", Encoding.Unicode.GetString(game.Read(Monster)!));
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(AppFolder.Real, "Backups"), "*", SearchOption.AllDirectories));
            var log = File.ReadAllLines(Assert.Single(LogFiles()));
            var version = FileVersionInfo.GetVersionInfo(Exe!).ProductVersion!.Split('+')[0];
            Assert.Contains($"PoE Redux v{version}, ", log[0]);
            Assert.EndsWith("ended: Done", log[^1]);
        }
        finally { TestGame.AsArchive = before; }
    }
}
