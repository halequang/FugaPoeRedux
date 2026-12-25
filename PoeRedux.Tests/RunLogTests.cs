using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>What a log says. The TL rules are in docs/product/requirements.md.</summary>
public sealed class RunLogTests : IDisposable
{
    private readonly string _before = RunLog.LogDirectory;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-tests-");

    public RunLogTests() => RunLog.LogDirectory = _folder.FullName;

    public void Dispose()
    {
        RunLog.LogDirectory = _before;
        _folder.Delete(true);
    }

    [Fact]
    public void The_first_line_names_the_version_of_the_app_and_of_Windows() // TL-1
    {
        RunLog.Start("apply", "PoE1").Dispose();

        var log = Assert.Single(_folder.GetFiles("*.log"));
        // The tests run as the app here, with the version in PoeRedux.Tests.csproj. The library has none and says 1.0.0.
        Assert.EndsWith($" PoE Redux v9.8.7, {Environment.OSVersion.VersionString}, apply, PoE1", File.ReadLines(log.FullName).First());
    }

    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    private static Dictionary<string, byte[]> Files() => new() { [A] = Text("a"), [B] = Text("b") };

    private string Newest(string action) => File.ReadAllText(_folder.GetFiles($"* {action} *.log").MaxBy(f => f.Name, StringComparer.Ordinal)!.FullName);

    private sealed class Nowhere : IProgress<PatchProgress>
    {
        public void Report(PatchProgress value) { }
    }

    [Fact]
    public void The_last_line_shows_how_far_a_run_came() // TL-2
    {
        using var game = new TestGame(Files());
        using (var log = RunLog.Start("apply", "PoE1"))
            Assert.Throws<CrashException>(() => game.Apply(log.Stages(new CrashAt(PatchStage.Saving)), Append("1", A, B)));

        var stages = Newest("apply").Split('\n').Where(l => l.Contains(" stage: ")).Select(l => l[(l.IndexOf(" stage: ", StringComparison.Ordinal) + 8)..].Trim());
        Assert.Equal(["looking for the files to change", "checking 2 files", "writing 2 files", "saving the index"], stages);
        Assert.EndsWith("saving the index", Newest("apply").TrimEnd());
    }

    [Fact]
    public void A_stage_is_in_the_file_while_the_run_goes_on() // TL-2
    {
        using var log = RunLog.Start("apply", "PoE1");
        log.Stages(new Nowhere()).Report(new(PatchStage.Saving, 0, 0));

        using var file = new FileStream(_folder.GetFiles("*.log").Single().FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Assert.EndsWith("stage: saving the index", new StreamReader(file).ReadToEnd().TrimEnd());
    }

    [Fact]
    public void Each_patch_says_how_many_files_it_planned() // TL-3
    {
        using var game = new TestGame(Files());

        var result = game.Apply(Append("1", A, B), Append("2", B), Append("3", "metadata/none.ot"), new ObjectPatch("Metadata/PoeRedux/Thing", "x"));

        Assert.Equal([2, 1, 0, 1], result.Planned!);
    }

    [Fact]
    public void A_crash_gets_its_own_log_and_is_told_about_until_it_was_read() // TL-4, TL-5
    {
        Assert.Null(RunLog.UnreadCrash());

        RunLog.Crash(new InvalidOperationException("on purpose"));

        Assert.Contains("System.InvalidOperationException: on purpose", Newest("crash"));
        Assert.Equal("PoeRedux closed because of an error last time. The log is in the Logs folder.", RunLog.UnreadCrash());
        RunLog.CrashWasRead();
        Assert.Null(RunLog.UnreadCrash());
    }

    [Theory]
    [InlineData("apply", true)]
    [InlineData("restore", true)]
    [InlineData("find", false)]
    public void A_crash_during_a_run_says_what_to_do(string action, bool isRun) // TL-6
    {
        using (RunLog.Start(action, "PoE1"))
            RunLog.Crash(new InvalidOperationException());

        Assert.Equal(isRun, RunLog.UnreadCrash()!.English.EndsWith(" Apply again, or restore the originals.", StringComparison.Ordinal));
        Assert.Equal(isRun, Newest(action).Contains("The app closed because of an error."));
        Assert.Equal(isRun, Newest("crash").Contains("during: " + action));

        // A run that ended is not the cause.
        RunLog.Crash(new InvalidOperationException());
        Assert.EndsWith("Logs folder.", RunLog.UnreadCrash());
    }

    [Fact]
    public void Other_logs_do_not_push_out_the_runs() // TL-7
    {
        for (var i = 0; i < 25; i++)
            foreach (var action in (string[])["apply", "restore", "find", "crash"])
                File.WriteAllText(Path.Combine(_folder.FullName, $"2026-01-{i + 1:00}_00-00-00 {action} PoE1.log"), "");

        RunLog.Start("find", "PoE1").Dispose();

        int Count(string action) => _folder.GetFiles($"* {action} *.log").Length;
        Assert.Equal(20, Count("apply") + Count("restore"));
        Assert.Equal(20, Count("find") + Count("crash"));
        Assert.True(File.Exists(Path.Combine(_folder.FullName, "2026-01-25_00-00-00 apply PoE1.log")));
    }

    [Fact]
    public void A_log_that_cannot_be_written_stops_nothing() // TL-8
    {
        var file = Path.Combine(_folder.FullName, "a file");
        File.WriteAllText(file, "");
        RunLog.LogDirectory = file;
        using var game = new TestGame(Files());

        var log = RunLog.Start("apply", "PoE1");
        game.Apply(log.Stages(new Nowhere()), Append("1", A));
        log.Dispose();
        log.Line("late");
        RunLog.Crash(new InvalidOperationException());

        Assert.Equal("a1", game.ReadText(A));
        Assert.Null(RunLog.UnreadCrash());
    }

    private MainWindowViewModel Window(string path)
    {
        AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = path;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
    }

    [Fact]
    public async Task The_window_says_once_that_the_app_crashed() // TL-5
    {
        using var game = new TestGame(Files());
        RunLog.Crash(new InvalidOperationException());

        var first = Window(game.IndexPath);
        await first.CrashCheck;
        await first.InstallCheck; // it can hold the game file open after the crash check is done
        Assert.Equal(("warning", "PoeRedux closed because of an error last time. The log is in the Logs folder."), (first.StatusKind, first.StatusText));

        var second = Window(game.IndexPath);
        await second.CrashCheck;
        await second.InstallCheck; // it can hold the game file open after the crash check is done
        Assert.DoesNotContain("closed because", second.StatusText);
    }

    [Fact]
    public async Task What_happened_to_the_game_goes_first_and_the_crash_is_told_later() // TL-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files());
        RunLog.Crash(new InvalidOperationException());

        var window = Window(game.IndexPath);
        await window.CrashCheck;
        await window.InstallCheck; // it can hold the game file open after the crash check is done

        Assert.Equal(MainWindowViewModel.ReplacedText(1, ReplacedBy.Launcher), window.StatusText);
        Assert.NotNull(RunLog.UnreadCrash());
    }

    [Fact]
    public async Task Apply_and_Restore_log_their_stages_and_counts() // TL-2, TL-3
    {
        using var game = new TestGame(Files());
        var window = Window(game.IndexPath);
        await window.InstallCheck;

        await window.ApplyCommand.ExecuteAsync(null);

        var log = Newest("apply");
        Assert.Contains("stage: opening the game file", log);
        Assert.Contains("stage: looking for the files to change", log);
        Assert.Contains("planned files: camera 2", log); // its two files, though it finds nothing in them

        game.Apply(Append("1", A));
        window = Window(game.IndexPath);
        await window.InstallCheck;
        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Contains("stage: writing 1 files", Newest("restore"));
    }
}
