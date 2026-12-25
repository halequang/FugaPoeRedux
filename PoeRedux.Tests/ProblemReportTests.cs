using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>The text for an issue. The RP rules are in docs/product/requirements.md.</summary>
public sealed class ProblemReportTests : IDisposable
{
    private const string GamePath = @"D:\Secret place\Games\Path of Exile 2\Content.ggpk";
    private readonly DirectoryInfo _logs = Directory.CreateTempSubdirectory("poeredux-report-");
    private readonly string _logsBefore = RunLog.LogDirectory;

    public ProblemReportTests() => RunLog.LogDirectory = _logs.FullName;

    public void Dispose()
    {
        RunLog.LogDirectory = _logsBefore;
        _logs.Delete(true);
    }

    private void Log(string name, params string[] lines) => File.WriteAllLines(Path.Combine(_logs.FullName, name + ".log"), lines);

    private static string Report(string says = "", string path = GamePath, IReadOnlyList<IPatch>? patches = null, params string[] users) =>
        new ProblemReport(PoeGame.PoE2, path, patches ?? [], 5, 0, says).ToString(users.Length > 0 ? users : ["Ann"]);

    [Fact]
    public void It_has_what_is_needed_to_set_the_choices_up_again() // RP-2
    {
        var patches = PatchCatalog.Create(PoeGame.PoE2);
        ((IPatchSettings)patches.Single(p => p.Id == "camera")).LoadSettings(new JsonObject { ["zoom"] = 3.1 });
        Log("2026-12-23_10-00-00 apply PoE2", "old");
        Log("2026-12-23_11-00-00 restore PoE2", "10:00:00.000 newest");
        Log("2026-12-23_12-00-00 apply PoE1", "other game");
        Log("2026-12-23_13-00-00 find PoE2", "a search");

        var report = Report("Something failed.", patches: [.. patches.Where(p => p.Id is "camera" or "minimap")]);

        Assert.StartsWith($"PoE Redux {GitHubUpdateChecker.GetCurrentVersion()}, {Environment.OSVersion.VersionString}", report);
        if (OperatingSystem.IsWindows()) // a path of Windows
            Assert.Contains(@"Game: PoE2, standalone, …\Path of Exile 2\Content.ggpk", report);
        Assert.Contains("Patched files: 5", report);
        Assert.Contains("The app says: Something failed.", report);
        Assert.Contains("- camera {\"zoom\":3.1}", report);
        Assert.Contains("- minimap" + Environment.NewLine, report);
        Assert.Contains("10:00:00.000 newest", report);
        Assert.All(["old", "other game", "a search"], t => Assert.DoesNotContain(t + Environment.NewLine, report));
    }

    [Fact]
    public void Without_a_log_or_a_game_file_it_says_so() // RP-2
    {
        var report = Report(path: "");
        Assert.Contains("Game: PoE2, launcher not known, no game file chosen", report);
        Assert.Contains("There is no log of an Apply or Restore of PoE2.", report);
    }

    [Theory]
    [InlineData(@"Unexpected data in C:\Users\Ann\AppData\Local\PoeRedux\poe2.backup.json.")]
    [InlineData(@"{""path"":""C:\\Users\\ANN\\x""}")]
    [InlineData("in /mnt/c/Users/ann/x")]
    [InlineData(@"\\pc\share\Ann-files\x, owner: Ann")]
    public void The_user_name_is_nowhere(string error) // RP-3
    {
        Log("2026-12-23_11-00-00 apply PoE2", "10:00:00.000 error: " + error);
        var report = Report(error);
        Assert.DoesNotContain("Ann", report, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<user>", report);
    }

    [Theory]
    [InlineData(@"C:\Users\ANNSMI~1\AppData\Local\Temp\x", @"C:\Users\<user>\AppData\Local\Temp\x")]
    [InlineData(@"C:\Users\Someone Else\x", @"C:\Users\<user>\x")]
    [InlineData("Annul the Channel", "Annul the Channel")]
    public void Other_names_of_a_user_folder_go_too_and_words_stay(string text, string expected) => // RP-3
        Assert.Contains("The app says: " + expected + Environment.NewLine, Report(text));

    [Theory]
    [InlineData(GamePath, @"…\Path of Exile 2\Content.ggpk")]
    [InlineData(@"D:\Secret place\steamapps\common\Path of Exile 2\Bundles2\_.index.bin", @"Steam, …\Path of Exile 2\Bundles2\_.index.bin")]
    [InlineData(@"D:\Path of Exile 2\Content.ggpk", @"…\Path of Exile 2\Content.ggpk")]
    public void The_place_of_the_game_is_left_out(string path, string expected) // RP-3
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Paths of Windows");
        Log("2026-12-23_11-00-00 apply PoE2", "10:00:00.000 file: " + @"E:\Old secret\PoE\Content.ggpk", "10:00:00.000 error: " + path.ToUpperInvariant());
        var report = Report("In " + path.Replace(@"\", @"\\") + " and " + path.Replace('\\', '/'), path);
        Assert.Contains(expected, report);
        Assert.Contains(@"file: …\PoE\Content.ggpk", report);
        Assert.DoesNotContain("secret", report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("D:", report);
    }

    [Theory]
    [InlineData(200, 0)]
    [InlineData(201, 1)]
    [InlineData(557, 357)]
    public void A_long_log_is_cut_in_the_middle_and_says_so(int count, int left) // RP-5
    {
        Log("2026-12-23_11-00-00 apply PoE2", [.. Enumerable.Range(1, count).Select(i => $"line {i};")]);
        var report = Report();
        Assert.Contains("line 1;", report);
        Assert.Contains($"line {count};", report);
        Assert.Equal(left > 0, report.Contains($"… {left} lines left out …"));
        Assert.Equal(count - left, report.Split("line ").Length - 1);
    }

    [Theory]
    [InlineData("2026-12-23_12-00-00", true)]
    [InlineData("2026-12-23_10-00-00", false)]
    public void The_log_of_a_crash_after_the_run_is_added(string time, bool added)
    {
        Log("2026-12-23_11-00-00 apply PoE2", "the run");
        Log(time + " crash app", "the crash");
        Assert.Contains("the run", Report());
        Assert.Equal(added, Report().Contains("the crash"));
    }

    private sealed class Shown : IWindowServices
    {
        public List<(string Report, string Page)> Reports { get; } = [];
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(false);
        public void Open(string pathOrUrl) => throw new InvalidOperationException("Nothing opens before a click in the report.");
        public Task ShowReportAsync(string report, string issuePage)
        {
            Reports.Add((report, issuePage));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task It_is_offered_after_an_error_and_shown_before_it_is_copied() // RP-1, RP-4, RP-6
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { ["metadata/a.ot"] = Text("a") });
        AppSettings.FilePath = Path.Combine(_logs.FullName, "settings.json");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        var shown = new Shown();
        var window = new MainWindowViewModel(checkForUpdate: false) { Window = shown };
        await window.InstallCheck;
        Assert.False(window.CanReport);

        var changed = new List<string?>();
        window.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        window.Notice = new Notice(NoticeKind.Error, Phrase.Raw("It broke."));
        Assert.True(window.CanReport);
        Assert.Contains(nameof(window.CanReport), changed);

        await window.ReportCommand.ExecuteAsync(null);
        var (report, page) = Assert.Single(shown.Reports);
        Assert.Contains("The app says: It broke.", report);
        Assert.Contains("- camera", report);
        Assert.Equal("https://github.com/runninghorseq/FugaPoeRedux/issues/new", page);

        window.Notice = new Notice(NoticeKind.Success, Phrase.Raw("Fine."));
        Assert.False(window.CanReport);
    }

    [Fact]
    public async Task It_is_offered_after_a_crash() // RP-1
    {
        AppSettings.FilePath = Path.Combine(_logs.FullName, "settings.json");
        RunLog.Crash(new InvalidOperationException("Boom"));
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.CrashCheck;
        await window.InstallCheck; // it can hold the game file open after the crash check is done
        Assert.True(window.CanReport);
        Assert.Contains("Boom", window.MakeReport());
    }
}
