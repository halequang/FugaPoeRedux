using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>The window with what ran. The LW rules are in docs/product/logs-and-crashes.md.</summary>
public sealed class RecentLogsTests : IDisposable
{
    private const string A = "metadata/a.ot";
    private const string Promise = "10:00:00.001 The last line says how this ended.";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-logs-");
    private readonly string _before = RunLog.LogDirectory;

    public RecentLogsTests() => RunLog.LogDirectory = _folder.FullName;

    public void Dispose()
    {
        RunLog.LogDirectory = _before;
        _folder.Delete(true);
    }

    private void Log(string name, params string[] lines) => File.WriteAllLines(Path.Combine(_folder.FullName, name + ".log"), lines);

    private static LogsViewModel Logs(string? action = null, params string[] paths) => new(RunLog.Recent(), paths, name => "report with " + name, action);

    private static TestGame NewGame() => new(new Dictionary<string, byte[]> { [A] = Text("a") });

    private sealed class Asked(bool yes = true) : IWindowServices
    {
        public LogsViewModel? Logs { get; private set; }
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(yes);
        public void Open(string pathOrUrl) { }
        public Task ShowLogsAsync(LogsViewModel logs)
        {
            Logs = logs;
            return Task.CompletedTask;
        }
    }

    private async Task<(MainWindowViewModel Window, Asked Asked)> Open(TestGame game, params IPatch[] patches)
    {
        AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = [.. patches.Select(p => p.Id)];
        settings.Save();
        var asked = new Asked();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => [.. patches]) { Window = asked };
        await window.InstallCheck;
        await window.CrashCheck;
        await window.InstallCheck; // it can hold the game file open after the crash check is done
        return (window, asked);
    }

    // Logs of the same second would have the same name.
    private LoggedRun Newest(string action)
    {
        var run = RunLog.Recent().First(r => r.Action == action);
        File.Move(Path.Combine(_folder.FullName, run.Name), Path.Combine(_folder.FullName, run.Name + ".seen"), true);
        return run;
    }

    [Fact]
    public async Task Every_run_says_how_it_ended() // LW-2, LW-3
    {
        using var game = NewGame();
        var (window, _) = await Open(game, Append("1", A));
        await window.TryCommand.ExecuteAsync(null);
        Assert.Equal(RunEnd.Done, Newest("try").End);
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal((RunEnd.Done, "PoE1"), (RunLog.Recent()[0].End, Newest("apply").About));
        await window.CheckBackupCommand.ExecuteAsync(null);
        Assert.Equal(RunEnd.Done, Newest("check").End);
        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Equal(RunEnd.Done, Newest("restore").End);

        (window, _) = await Open(game, new TextPatch("Lost", _ => null, A));
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(RunEnd.Warnings, Newest("apply").End);

        (window, _) = await Open(game, Append("1", A));
        using (File.Open(game.IndexPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(("error", RunEnd.Failed), (window.StatusKind, Newest("apply").End));
    }

    [Fact]
    public async Task A_stopped_run_says_so() // LW-2
    {
        using var game = NewGame();
        MainWindowViewModel? running = null;
        var patch = new TextPatch("Slow", s => { running!.StopRunAsync(); return s + "1"; }, A);
        (running, _) = await Open(game, patch);
        await running.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(MainWindowViewModel.StoppedText, running.StatusText);
        Assert.Equal(RunEnd.Stopped, Newest("apply").End);
    }

    [Fact]
    public void A_log_that_does_not_say_it_is_not_judged() // LW-3
    {
        Log("2026-12-23_10-00-00 apply PoE1", "10:00:00.000 PoE Redux v1.2.4", "10:00:05.000 result: checked 1");
        Log("2026-12-23_11-00-00 apply PoE1", "10:00:00.000 PoE Redux v1.2.5", Promise, "10:00:05.000 stage: saving the index");
        Log("2026-12-23_12-00-00 restore PoE2", "10:00:00.000 PoE Redux v1.2.5", Promise, "10:00:05.000 ended: Warnings");
        // Words of an error are not the end.
        Log("2026-12-23_13-00-00 apply PoE1", "10:00:00.000 PoE Redux v1.2.5", Promise, "10:00:05.000 error: ended: Done", "ended: Done");
        Log("2026-12-23_14-00-00 find PoE1", "10:00:00.000 nothing the player started");
        Log("notes", "from the player");

        var rows = Logs().Rows;

        Assert.Equal(["Not finished", "Warnings", "Not finished", null], rows.Select(r => r.Result));
        Assert.Equal(["Apply", "Restore original", "Apply", "Apply"], rows.Select(r => r.What));
        Assert.Equal("23 Dec 2026 12:00, PoE 2", rows[1].When);
        Assert.Equal("Restore original, 23 Dec 2026 12:00, PoE 2, Warnings", rows[1].Name);
        Assert.False(rows[3].IsBad || rows[3].IsWarning || rows[3].IsGood);
    }

    [Fact]
    public void A_crash_leaves_its_run_unfinished() // LW-3
    {
        using (RunLog.Start("apply", "PoE1"))
            RunLog.Crash(new InvalidOperationException("Boom"));
        var runs = RunLog.Recent().ToDictionary(r => r.Action, r => r.End);
        Assert.Equal((RunEnd.NotFinished, RunEnd.Failed), (runs["apply"], runs["crash"]));
    }

    [Fact]
    public void Names_and_places_are_not_in_the_window() // LW-4
    {
        var place = OperatingSystem.IsWindows() ? @"D:\Secret\Path of Exile\Content.ggpk" : "/Secret/Path of Exile/Content.ggpk";
        var moved = place.Replace("Secret", "Hidden");
        string[] log = [$"10:00:00.000 file: {place}", $"10:00:00.000 install: PoE1 {moved}, 5 files", $"10:00:00.000 error: in {moved} and {place}",
            @"10:00:00.000 C:\Users\Ann\x of Ann"];

        var text = ProblemReport.Shown(log, [], ["Ann"]);

        Assert.All(["Secret", "Hidden", "Ann"], t => Assert.DoesNotContain(t, text));
        Assert.Contains("Path of Exile", text);
        Assert.Equal(log.Length, text.Split(Environment.NewLine).Length);
        // The address of a download is no place on this PC.
        Assert.Contains("https://github.com/a/b/c.exe", ProblemReport.Shown(["10:00:00.000 file: https://github.com/a/b/c.exe"], [], []));
    }

    [Fact]
    public void The_window_shows_the_chosen_log() // LW-4
    {
        Log("2026-12-23_10-00-00 apply PoE1", $@"10:00:00.000 C:\Users\{Environment.UserName}\one");
        Log("2026-12-23_11-00-00 apply PoE1", "10:00:00.000 two");
        var logs = Logs();
        Assert.Equal("10:00:00.000 two", logs.Text);

        var heard = false;
        logs.PropertyChanged += (_, e) => heard |= e.PropertyName == nameof(logs.Text);
        logs.Chosen = logs.Rows[1];
        Assert.Equal((true, @"10:00:00.000 C:\Users\<user>\one"), (heard, logs.Text));
        Assert.Equal("report with 2026-12-23_10-00-00 apply PoE1.log", logs.MakeReport());

        File.Delete(Path.Combine(_folder.FullName, logs.Rows[1].Run.Name));
        Assert.Equal("This log cannot be read any more.", logs.Text);
    }

    [Fact]
    public async Task The_report_takes_the_chosen_log() // LW-5
    {
        using var game = NewGame();
        Log("2026-12-23_10-00-00 restore PoE2", "10:00:00.000 the old one");
        Log("2026-12-23_11-00-00 apply PoE1", "10:00:00.000 the newest");
        var (window, asked) = await Open(game, Append("1", A));
        Assert.Contains("the newest", window.MakeReport());

        await window.ShowLogsCommand.ExecuteAsync(null);
        var logs = asked.Logs!;
        logs.Chosen = logs.Rows.Single(r => r.Run.About == "PoE2");
        var report = logs.MakeReport();

        Assert.Contains("The player chose the log below. Everything above is from now, and about PoE1.", report);
        Assert.Contains("the old one", report);
        Assert.DoesNotContain("the newest", report);
    }

    [Fact]
    public async Task After_a_crash_the_notice_opens_that_log() // LW-6
    {
        using var game = NewGame();
        RunLog.Crash(new InvalidOperationException("Boom"));
        Log("2999-01-01_00-00-00 apply PoE1", "10:00:00.000 a newer run");
        var (window, asked) = await Open(game, Append("1", A));
        Assert.Equal((true, StatusOffer.Report), (window.OffersCrashLog, window.Offer));

        await window.ShowCrashLogCommand.ExecuteAsync(null);
        Assert.Contains("Boom", asked.Logs!.Text);

        window.Notice = new Notice(NoticeKind.Error, Phrase.Raw("Another."));
        Assert.False(window.OffersCrashLog);
    }

    [Fact]
    public void Without_logs_the_window_says_so() // Accepted when
    {
        Assert.False(Logs().HasRows);
        RunLog.LogDirectory = Path.Combine(_folder.FullName, "not there");
        Assert.Equal((false, ""), (Logs("crash").HasRows, Logs().Text));
    }

    [Fact]
    public async Task It_is_off_while_the_app_works() // LW-1, MN-2
    {
        using var game = NewGame();
        var (window, _) = await Open(game, Append("1", A));
        Assert.True(window.ShowLogsCommand.CanExecute(null));
        window.IsBusy = true;
        Assert.Equal((false, (string)MainWindowViewModel.BusyText), (window.ShowLogsCommand.CanExecute(null), window.LogsTip));
    }
}
