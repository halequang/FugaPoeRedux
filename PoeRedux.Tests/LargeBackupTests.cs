using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>The question before a large backup. The BW rules are in docs/product/requirements.md.</summary>
public sealed class LargeBackupTests : IDisposable
{
    private const string First = "metadata/a.ot", Second = "metadata/b.ot";
    private const int Length = 1000;

    private readonly long _limit = Preflight.LargeBackup;

    public LargeBackupTests() => Preflight.LargeBackup = Length;

    public void Dispose() => Preflight.LargeBackup = _limit;

    private static Dictionary<string, byte[]> Files() => new() { [First] = Text(new string('a', Length)), [Second] = Text(new string('b', Length)) };

    private sealed class Marks(string suffix, params string[] paths) : IPatch
    {
        public string Id => "marks";
        public string Name => Id;
        public string Description => Id;

        public void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan)
        {
            foreach (var path in paths)
                plan.Add(Helpers.GameTree.FindFile(root, path)!, bytes => [.. bytes, .. Text(suffix)]);
        }
    }

    // Apply as the window runs it. It notes each question and answers with the given value.
    private static PatchResult Apply(TestGame game, List<long> asked, bool answer, IPatch patch, bool trying = false)
    {
        var preflight = new Preflight(game.IndexPath, PoeGame.PoE1, restoring: false)
        {
            FreeSpace = _ => long.MaxValue,
            AskLargeBackup = bytes => { asked.Add(bytes); return answer; },
        };
        return GameIndex.Use(game.IndexPath, parsePaths: true, index => trying
            ? PatchRunner.Try(index, [patch], BackupStore.OpenToTry(PoeGame.PoE1, game.IndexPath, index), preflight: preflight)
            : PatchRunner.Run(index, [patch], BackupStore.Open(PoeGame.PoE1, game.IndexPath, index), preflight: preflight));
    }

    private static string[] Backups() => Directory.Exists(BackupStore.BackupDirectory) ? Directory.GetFiles(BackupStore.BackupDirectory) : [];

    [Fact]
    public void The_limit_is_one_gigabyte() => Assert.Equal(1L << 30, _limit); // BW-1

    [Fact]
    public void No_changes_nothing_and_yes_goes_on() // BW-1
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();
        List<long> asked = [];

        Assert.ThrowsAny<OperationCanceledException>(() => Apply(game, asked, false, new Marks(" 1", First, Second)));
        Assert.Equal([2L * Length], asked);
        Assert.Equal(before, game.Snapshot());
        Assert.Empty(Backups());

        asked.Clear();
        Assert.Equal(2, Apply(game, asked, true, new Marks(" 1", First, Second)).FilesBackedUp);
        Assert.Equal([2L * Length], asked);
    }

    [Fact]
    public void Exactly_the_limit_is_not_asked_about() // BW-1
    {
        using var game = new TestGame(Files());
        List<long> asked = [];
        Assert.Equal(1, Apply(game, asked, false, new Marks(" 1", First)).FilesBackedUp);
        Assert.Empty(asked);
    }

    [Fact]
    public void Originals_in_the_backup_do_not_count() // BW-2
    {
        using var game = new TestGame(Files());
        List<long> asked = [];
        Apply(game, asked, false, new Marks(" 1", First));
        // Only the second is new, which is not over the limit, and then none.
        Assert.Equal(2, Apply(game, asked, false, new Marks(" 2", First, Second)).FilesWritten);
        Assert.Equal(2, Apply(game, asked, false, new Marks(" 3", First, Second)).FilesWritten);
        Assert.Empty(asked);
    }

    [Fact]
    public void Try_does_not_ask()
    {
        using var game = new TestGame(Files());
        List<long> asked = [];
        Assert.Equal(2L * Length, Apply(game, asked, false, new Marks(" 1", First, Second), trying: true).OriginalBytes);
        Assert.Empty(asked);
    }

    private sealed class Answers(Func<Task<bool>> answer) : IWindowServices
    {
        public List<(string Title, string Text)> Asked { get; } = [];
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel)
        {
            Asked.Add((title, message));
            return answer();
        }
        public void Open(string pathOrUrl) { }
    }

    private static async Task<MainWindowViewModel> Open(TestGame game, IWindowServices services)
    {
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["marks"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => [new Marks(" 1", First, Second)]) { Window = services };
        await window.InstallCheck;
        return window;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_window_asks_once(bool yes) // BW-1
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();
        var services = new Answers(() => Task.FromResult(yes));
        var window = await Open(game, services);

        await window.ApplyCommand.ExecuteAsync(null);

        var (title, text) = Assert.Single(services.Asked);
        Assert.Equal("Back up 1 MB first?", title);
        Assert.Contains("needs up to 1 MB on drive", text);
        Assert.False(window.IsBusy);
        Assert.Equal("success", window.StatusKind);
        if (yes)
            Assert.StartsWith("Applied 1 patch, 2 files changed", window.StatusText);
        else
        {
            Assert.Equal("Stopped. No game file was changed.", window.StatusText);
            Assert.Equal(before, game.Snapshot());
        }
        var log = File.ReadAllText(Directory.GetFiles(RunLog.LogDirectory, "*apply*").Order().Last());
        Assert.Contains($"asked: back up {2 * Length} bytes", log);
        Assert.Contains(yes ? "ended: Done" : "ended: Stopped", log);
    }

    [Fact]
    public async Task Closing_the_app_does_not_wait_for_an_answer() // CA-4
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var window = await Open(game, new Answers(() => { asked.TrySetResult(); return new TaskCompletionSource<bool>().Task; }));
        var run = window.ApplyCommand.ExecuteAsync(null);
        var limit = TimeSpan.FromSeconds(20);
        await asked.Task.WaitAsync(limit, TestContext.Current.CancellationToken);

        await window.StopRunAsync().WaitAsync(limit, TestContext.Current.CancellationToken);
        await run.WaitAsync(limit, TestContext.Current.CancellationToken);

        Assert.Equal(before, game.Snapshot());
    }
}
