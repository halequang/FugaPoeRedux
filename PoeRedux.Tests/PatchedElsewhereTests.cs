using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A patched game whose backup is in another Windows account. The PE rules are in docs/product/requirements.md.</summary>
public class PatchedElsewhereTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    private static Dictionary<string, byte[]> Files(string a = "a") => new() { [A] = Text(a), [B] = Text("b") };

    // Another Windows account, or a new Windows: the same game, and a backup folder of its own.
    private static string SwitchAccount(string? to = null)
    {
        var from = BackupStore.BackupDirectory;
        BackupStore.BackupDirectory = to ?? from + " of another account";
        return from;
    }

    private static string? Mark(TestGame game) => game.ReadText(InstallMark.Path);

    private static InstallState State(TestGame game) => GameIndex.Check(game.IndexPath, PoeGame.PoE1).State;

    private static PatchResult ApplyConfirmed(TestGame game, params IPatch[] patches) => GameIndex.Use(game.IndexPath, true,
        index => PatchRunner.Run(index, patches, BackupStore.Open(PoeGame.PoE1, game.IndexPath, index), notPatched: true));

    [Fact]
    public void Another_account_cannot_patch_over_it() // PE-3, PE-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var first = SwitchAccount();
        var before = game.Snapshot();

        Assert.Equal(InstallState.PatchedElsewhere, State(game));
        Assert.Throws<PatchedElsewhereException>(() => game.Apply(Append("2", A)));
        Assert.Throws<PatchedElsewhereException>(() => game.Apply(Append("2", B)));
        Assert.Throws<PatchedElsewhereException>(() => ApplyConfirmed(game, Append("2", A)));
        Assert.Equal(before, game.Snapshot());
        Assert.Null(game.Backup);

        // The first account restores, and then the second can patch.
        var second = SwitchAccount(first);
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
        SwitchAccount(second);
        Assert.Equal(InstallState.Known, State(game));
        game.Apply(Append("2", A));
        Assert.Equal("a2", game.ReadText(A));
        SwitchAccount(first);
        Assert.Equal(InstallState.PatchedElsewhere, State(game));
        SwitchAccount(second);
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public void Verified_files_can_be_patched() // PE-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        SwitchAccount();
        game.Install(Files("new"));

        Assert.Equal(InstallState.Known, State(game));
        game.Apply(Append("2", A));
        game.Restore();

        Assert.Equal("new", game.ReadText(A));
    }

    [Fact]
    public void A_backup_that_is_put_back_works()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var first = SwitchAccount();
        Assert.Equal(InstallState.PatchedElsewhere, State(game));
        Directory.Move(first, BackupStore.BackupDirectory);

        Assert.Equal(InstallState.Known, State(game));
        game.Restore();

        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public void An_old_backup_of_this_account_is_not_used() // the other account patched after the game was updated
    {
        using var game = new TestGame(Files());
        game.Apply(new TextPatch("empty", _ => "", A));
        var first = SwitchAccount();
        game.Install(Files("new"));
        game.Apply(new TextPatch("empty", _ => "", A)); // the same bytes as the first account wrote
        SwitchAccount(first);

        Assert.Equal(InstallState.PatchedElsewhere, State(game));
        Assert.Throws<PatchedElsewhereException>(() => game.Apply(Append("2", A)));
        Assert.Throws<PatchedElsewhereException>(() => game.Restore());

        Assert.Equal("", game.ReadText(A));
    }

    [Fact]
    public void The_mark_says_what_the_game_holds() // PE-1, PE-2
    {
        using var game = new TestGame(Files());
        Assert.Null(Mark(game));
        game.Apply(new TextPatch("nothing", _ => null, A));
        Assert.Null(Mark(game)); // an unpatched game is left alone

        var result = game.Apply(Append("1", A));
        Assert.Matches("^PoeRedux patched [0-9a-f]{32}$", Mark(game));
        Assert.Equal((1, 1), (result.FilesWritten, game.Backup!.PatchedCount)); // it is not counted
        var mark = Mark(game);
        game.Apply(Append("2", A, B));
        Assert.Equal(mark, Mark(game));

        game.Apply(new TextPatch("nothing", _ => null, A)); // all patches out, without Restore
        Assert.Equal("PoeRedux restored", Mark(game));
        game.Apply(Append("3", A));
        Assert.Equal(mark, Mark(game));

        Assert.Equal(1, game.Restore().FilesRestored);
        Assert.Equal("PoeRedux restored", Mark(game));
        Assert.Null(game.Backup);
        Assert.Equal(0, game.CountReplaced());
    }

    [Fact]
    public void Files_without_a_backup_keep_it_patched()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Backup!.DeleteOriginals();

        game.Restore();

        Assert.StartsWith("PoeRedux patched ", Mark(game));
        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A))); // this account knows more
        SwitchAccount();
        Assert.Throws<PatchedElsewhereException>(() => game.Apply(Append("2", A)));
    }

    [Fact]
    public void Added_objects_alone_count_as_patched()
    {
        using var game = new TestGame(Files());
        game.Apply(new ObjectPatch("Metadata/PoeRedux/TestMarker", "object"));
        var first = SwitchAccount();

        Assert.Equal(InstallState.PatchedElsewhere, State(game));
        SwitchAccount(first);
        game.Restore();

        Assert.Equal("PoeRedux restored", Mark(game));
    }

    [Theory]
    [InlineData(PatchStage.Patching)]
    [InlineData(PatchStage.Writing)]
    [InlineData(PatchStage.Saving)]
    public void A_crash_never_separates_the_mark_from_the_patches(PatchStage stage) // PE-7
    {
        using var game = new TestGame(Files());
        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(stage), Append("1", A)));
        Assert.Equal(("a", null), (game.ReadText(A), Mark(game)));

        game.Apply(Append("1", A));
        var mark = Mark(game);
        Assert.Throws<CrashException>(() => GameIndex.Use(game.IndexPath, false, index =>
            PatchRunner.Restore(index, BackupStore.Open(PoeGame.PoE1, game.IndexPath, index), new CrashAt(stage))));
        Assert.Equal(("a1", mark), (game.ReadText(A), Mark(game)));

        game.Restore();
        Assert.Equal(("a", "PoeRedux restored"), (game.ReadText(A), Mark(game)));
    }

    [Fact]
    public void An_install_of_an_older_version_is_asked_about() // PE-6
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Restore();
        game.RemoveMark();
        SwitchAccount();

        Assert.Equal(InstallState.MaybePatched, State(game));
        Assert.Throws<MaybePatchedException>(() => game.Apply(Append("2", A)));
        Assert.Equal("a", game.ReadText(A));

        ApplyConfirmed(game, Append("2", A));
        Assert.Equal("a2", game.ReadText(A));
        game.Restore();
        Assert.Equal(("a", InstallState.Known), (game.ReadText(A), State(game)));
    }

    [Fact]
    public void An_install_this_account_patched_before_gets_its_mark()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.RemoveMark();
        Assert.Equal(InstallState.Known, State(game));

        var result = game.Apply(Append("1", A)); // nothing else to write

        Assert.Equal(0, result.FilesWritten);
        Assert.StartsWith("PoeRedux patched ", Mark(game));
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public void An_older_version_sees_the_mark_as_a_file_it_added()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));

        var list = JsonNode.Parse(File.ReadAllText(Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json")))!;
        var entry = list["files"]![InstallMark.Path]!;

        // 1.2.4 removes such a file when it restores, if the game holds the bytes with this hash.
        Assert.True((bool)entry["created"]!);
        Assert.Equal("", (string)entry["archive"]!);
        Assert.Equal(BackupStore.Hash(game.Read(InstallMark.Path)!), (string)entry["written"]![0]!);
        Assert.True(PatchPlan.IsObjectPath(InstallMark.Path));
    }

    [Fact]
    public void A_list_that_an_older_version_wrote_again_still_fits()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var path = Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json");
        var list = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        list.Remove("id");
        File.WriteAllText(path, list.ToJsonString());

        Assert.Equal(InstallState.Known, State(game));
        game.Apply(Append("2", A));
        Assert.Equal(InstallState.Known, State(game));
        game.Restore();

        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public void A_copy_from_before_a_later_apply_is_not_patched_over()
    {
        using var game = new TestGame(Files());
        using var copy = Beside(game, Files());
        game.Apply(Append("1", A));
        copy.CopyFrom(game);
        game.Apply(Append("2", A));
        game.Apply(Append("3", A));

        var error = Assert.Throws<InvalidOperationException>(() => copy.Apply(Append("4", A)));

        Assert.Contains(game.IndexPath, error.Message);
        Assert.Equal("a1", copy.ReadText(A));
    }

    // The window, with its settings and logs beside the backups.
    private static MainWindowViewModel Window(TestGame game, bool answer = false)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false) { Window = new Answers(answer) };
    }

    private sealed class Answers(bool answer) : IWindowServices
    {
        public List<string> Asked { get; } = [];
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel)
        {
            Asked.Add(message);
            return Task.FromResult(answer);
        }
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public void Open(string pathOrUrl) { }
    }

    [Fact]
    public async Task The_window_says_it_and_looks_again() // PE-3, PE-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        SwitchAccount();
        var window = Window(game);
        await window.InstallCheck;

        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.Equal(PatchedElsewhereException.Text, window.ApplyProblem);
        Assert.Equal(("warning", PatchedElsewhereException.Text), (window.StatusKind, window.StatusText));

        window.LookAgain(); // nothing changed
        Assert.False(window.ApplyCommand.CanExecute(null));
        game.Install(Files());
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(1));
        window.LookAgain();
        await window.InstallCheck;

        Assert.True(window.ApplyCommand.CanExecute(null));
        Assert.Equal("Game files untouched", window.StatusText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_window_asks_once(bool answer) // PE-6
    {
        const string Character = "metadata/characters/character.ot";
        const string Original = "version 2\r\nPositioned\r\n{\r\n}\r\n";
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [Character] = [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes(Original)] });
        game.Apply(Append("1", A));
        game.Restore();
        game.RemoveMark();
        SwitchAccount();
        var before = game.Snapshot();
        var window = Window(game, answer);
        await window.InstallCheck;
        Assert.Equal(("warning", MaybePatchedException.Text), (window.StatusKind, window.StatusText));
        Assert.True(window.ApplyCommand.CanExecute(null));

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Equal([MainWindowViewModel.MaybePatchedQuestion], ((Answers)window.Window!).Asked);
        if (answer)
        {
            Assert.DoesNotContain("Nothing was changed", window.StatusText);
            Assert.DoesNotContain("Error", window.StatusText);
        }
        else
        {
            Assert.Equal(("warning", "Nothing was changed. Verify the game files in your launcher, then apply again."), (window.StatusKind, window.StatusText));
            Assert.Equal(before, game.Snapshot());
        }
    }
}
