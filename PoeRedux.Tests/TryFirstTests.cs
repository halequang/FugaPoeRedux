using System.IO.Compression;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.ViewModels;
using PoeRedux.Services;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>See what Apply would do. The TF rules are in docs/product/requirements.md.</summary>
public class TryFirstTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";

    private static Dictionary<string, byte[]> Files() => new() { [A] = Text("a"), [B] = Text("b"), [C] = Text("c") };

    // The game's bundles and index, and every file of the backups, with their bytes.
    private static (Dictionary<string, string> Game, Dictionary<string, string> Backups) State(TestGame game) =>
        (game.Snapshot(), Directory.Exists(BackupStore.BackupDirectory)
            ? Directory.GetFiles(BackupStore.BackupDirectory, "*", SearchOption.AllDirectories)
                .ToDictionary(f => Path.GetRelativePath(BackupStore.BackupDirectory, f), f => BackupStore.Hash(File.ReadAllBytes(f)))
            : []);

    // What a run did, in the numbers Try shows.
    private static object Numbers(PatchResult r) =>
        (r.FilesChecked, r.FilesWritten, r.FilesRestored, r.FilesBackedUp, r.FilesReplacedByGame,
         string.Join(",", r.PatchesThatFoundNothing.Select(p => p.Id)), string.Join(",", r.Planned ?? []));

    public static TheoryData<string> Cases() => ["first", "again", "other", "nothing", "object", "replaced"];

    // An install in the state of the case, and the patches the next Apply uses.
    private static (TestGame Game, IPatch[] Patches) Case(string name)
    {
        var game = new TestGame(Files());
        switch (name)
        {
            case "first":
                return (game, [Append("1", A, B)]);
            case "again": // the same patches: nothing to write
                game.Apply(Append("1", A, B));
                return (game, [Append("1", A, B)]);
            case "other": // A goes back to its original, C is patched
                game.Apply(Append("1", A, B));
                return (game, [Append("2", B, C)]);
            case "nothing": // one patch finds nothing
                return (game, [Append("1", A), new TextPatch("none", _ => null, B)]);
            case "object": // a file under metadata/poeredux
                game.Apply(Append("1", A));
                return (game, [Append("1", A), new ObjectPatch("test_try", "added")]);
            case "replaced": // the game replaced a patched file in an update
                game.Apply(Append("1", A, B));
                game.Install(new Dictionary<string, byte[]> { [A] = Text("new"), [B] = Text("b"), [C] = Text("c") });
                return (game, [Append("1", A, B)]);
        }
        throw new ArgumentException(name);
    }

    // A button asks again only when the command says so.
    [Fact]
    public async Task The_button_goes_on_and_off_with_Apply()
    {
        using var game = new TestGame(Files());
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => [Append("1", A)]);
        var shown = window.TryCommand.CanExecute(null);
        window.TryCommand.CanExecuteChanged += (_, _) => shown = window.TryCommand.CanExecute(null);
        Assert.False(shown);

        window.GamePath = game.IndexPath;
        await window.InstallCheck;
        var patch = window.Groups.SelectMany(g => g.Items).Single();
        patch.IsSelected = true;
        Assert.Equal((true, true), (window.ApplyCommand.CanExecute(null), shown));
        patch.IsSelected = false;
        Assert.Equal((false, false), (window.ApplyCommand.CanExecute(null), shown));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Try_writes_nothing(string name) // TF-1
    {
        var (game, patches) = Case(name);
        using (game)
        {
            var before = State(game);

            game.Try(patches);

            var after = State(game);
            Assert.Equal(before.Game, after.Game);
            Assert.Equal(before.Backups, after.Backups);
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_numbers_are_those_of_the_Apply_that_follows(string name) // TF-2, TF-3, TF-4
    {
        var (game, patches) = Case(name);
        using (game)
        {
            var tried = game.Try(patches);
            var applied = game.Apply(patches);

            Assert.Equal(Numbers(applied), Numbers(tried));
        }
    }

    [Fact]
    public void The_room_is_that_of_the_new_originals() // TF-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));

        var tried = game.Try(Append("1", A, B, C));

        Assert.Equal(2, tried.FilesBackedUp);
        Assert.Equal(Text("b").Length + Text("c").Length, tried.OriginalBytes);
    }

    [Fact]
    public void What_would_stop_an_Apply_stops_the_try_and_changes_nothing() // TF-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        var zip = Directory.GetFiles(BackupStore.BackupDirectory, "*.zip").Single();
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Update))
        {
            archive.GetEntry(B)!.Delete();
            using var stream = archive.CreateEntry(B).Open();
            stream.Write("damaged"u8);
        }
        var before = State(game);

        var tried = Assert.Throws<DamagedBackupException>(() => game.Try(Append("2", A, B)));

        Assert.Equal(before.Game, State(game).Game);
        Assert.Equal(before.Backups, State(game).Backups);
        Assert.Equal(Assert.Throws<DamagedBackupException>(() => game.Apply(Append("2", A, B))).Message, tried.Message);
    }

    [Fact]
    public void A_damaged_list_is_left_where_it_is() // TF-1: reading the backup changes nothing either
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var list = Directory.GetFiles(BackupStore.BackupDirectory, "*.backup.json").Single();
        File.WriteAllText(list, "{ damaged");
        var before = State(game);

        game.Try(Append("1", A));

        Assert.Equal(before.Backups, State(game).Backups);
    }

    [Fact]
    public void Try_can_be_stopped() // TF-6
    {
        using var game = new TestGame(Files());
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => GameIndex.Use(game.IndexPath, parsePaths: true, index =>
            PatchRunner.Try(index, [Append("1", A)], BackupStore.OpenToTry(Models.PoeGame.PoE1, game.IndexPath, index), stop: stop.Token)));
    }

    // The window on the game with Camera on, its settings beside the backups.
    private static MainWindowViewModel Window(TestGame game)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera", "minimap"];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
    }

    private const string Character = "metadata/characters/character.ot";

    private static TestGame CameraGame() => new(new Dictionary<string, byte[]>
    {
        [Character] = [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("version 2\r\nPositioned\r\n{\r\n\tteam = 1\r\n}\r\n")],
    });

    [Fact]
    public async Task The_window_says_what_Apply_would_do_and_changes_nothing() // TF-1, TF-2, TF-3
    {
        using var game = CameraGame();
        var window = Window(game);
        await window.InstallCheck;
        var before = State(game);

        await window.TryCommand.ExecuteAsync(null);

        Assert.Equal("success", window.StatusKind);
        Assert.Equal("Tried, nothing was changed. Camera: 1 file, Minimap finds nothing. Apply would write 1 file. The backup needs up to "
            + Preflight.Size(game.Read(Character)!.Length) + " more.", window.StatusText);
        Assert.Equal(before.Game, State(game).Game);
        Assert.Equal(before.Backups, State(game).Backups);
        Assert.True(window.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_window_stops_a_try_with_Cancel() // TF-6
    {
        using var game = CameraGame();
        var window = Window(game);
        await window.InstallCheck;
        var before = State(game);

        var trying = window.TryCommand.ExecuteAsync(null);
        if (window.CanCancel)
            window.CancelRunCommand.Execute(null);
        await trying;

        Assert.Equal(before.Game, State(game).Game);
        Assert.False(window.IsBusy);
    }

    [Fact]
    public async Task A_running_game_stops_the_try_as_it_stops_Apply() // TF-5, AP-2
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = CameraGame();
        var window = Window(game);
        await window.InstallCheck;

        using (new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await window.TryCommand.ExecuteAsync(null);

        Assert.Equal("error", window.StatusKind);
        Assert.Contains("Close Path of Exile", window.StatusText);
    }

    [Fact]
    public void Too_little_room_stops_the_try_as_it_stops_Apply() // TF-5, AP-3
    {
        using var game = new TestGame(Files());
        var preflight = new Preflight(game.IndexPath, Models.PoeGame.PoE1, restoring: false) { FreeSpace = _ => 0 };
        var before = State(game);

        Assert.Throws<PreflightException>(() => GameIndex.Use(game.IndexPath, parsePaths: true, index =>
            PatchRunner.Try(index, [Append("1", A)], BackupStore.OpenToTry(Models.PoeGame.PoE1, game.IndexPath, index), preflight: preflight)));
        Assert.Equal(before.Game, State(game).Game);
        Assert.Equal(before.Backups, State(game).Backups);
    }

    [Fact]
    public async Task A_game_that_may_be_patched_says_Apply_would_ask() // TF-5, PE-6
    {
        var own = BackupStore.BackupDirectory;
        try
        {
            using var game = CameraGame();
            game.Apply(Append("1", Character));
            game.Restore();
            game.RemoveMark();
            BackupStore.BackupDirectory = own + " of another account";
            var window = Window(game);
            await window.InstallCheck;

            await window.TryCommand.ExecuteAsync(null);

            Assert.Equal(("warning", MainWindowViewModel.TriedAskText), (window.StatusKind, window.StatusText));
        }
        finally
        {
            BackupStore.BackupDirectory = own;
        }
    }

    [Fact]
    public async Task What_the_last_Apply_found_stays_after_a_try() // TF-1, in the window
    {
        using var game = CameraGame();
        var window = Window(game);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        var minimap = (MinimapViewModel)window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "minimap").Settings;
        var note = minimap.RevealNote;
        var settings = File.ReadAllBytes(AppSettings.FilePath);
        Assert.NotNull(note); // the test game has no minimap files

        await window.TryCommand.ExecuteAsync(null);

        Assert.Equal(note, minimap.RevealNote);
        Assert.Equal(settings, File.ReadAllBytes(AppSettings.FilePath));
    }

    [Fact]
    public void A_try_stopped_part_way_changes_nothing() // TF-6
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var before = State(game);
        using var stop = new CancellationTokenSource();
        var progress = new SyncProgress(p => { if (p.Stage != PatchStage.Preparing) stop.Cancel(); });

        Assert.ThrowsAny<OperationCanceledException>(() => GameIndex.Use(game.IndexPath, parsePaths: true, index =>
            PatchRunner.Try(index, [Append("2", A, B)], BackupStore.OpenToTry(Models.PoeGame.PoE1, game.IndexPath, index), progress, stop: stop.Token)));
        Assert.Equal(before.Game, State(game).Game);
        Assert.Equal(before.Backups, State(game).Backups);
    }

    // Reports at once, on the thread of the run.
    private sealed class SyncProgress(Action<PatchProgress> report) : IProgress<PatchProgress>
    {
        public void Report(PatchProgress value) => report(value);
    }
}
