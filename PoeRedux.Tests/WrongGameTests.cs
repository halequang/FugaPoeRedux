using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>The other game's file, and installs patched under the wrong game. The WG rules are in docs/product/requirements.md.</summary>
public class WrongGameTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    // The table is all that tells the games apart. Without one, the file could be from either.
    private static Dictionary<string, byte[]> Files(PoeGame? game)
    {
        var files = new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") };
        if (game is not null)
            files[game == PoeGame.PoE2 ? "data/balance/stats.datc64" : "data/stats.datc64"] = Text("table");
        return files;
    }

    private static PatchResult Apply(TestGame game, PoeGame chosen, params IPatch[] patches) => Apply(game, chosen, false, patches);

    private static PatchResult Apply(TestGame game, PoeGame chosen, bool notPatched, params IPatch[] patches) => GameIndex.Use(game.IndexPath, true,
        index => PatchRunner.Run(index, patches, BackupStore.Open(chosen, game.IndexPath, index), notPatched: notPatched));

    private static PatchResult Restore(TestGame game, PoeGame chosen) => GameIndex.Use(game.IndexPath, false,
        index => PatchRunner.Restore(index, BackupStore.Open(chosen, game.IndexPath, index)));

    // What an older version did: it saw no table to tell the game by, and wrote no install into the list.
    private static void PatchAsBefore(TestGame game, PoeGame chosen, params IPatch[] patches)
    {
        Apply(game, chosen, notPatched: true, patches); // it did not ask
        game.RemoveMark();
        var path = Path.Combine(BackupStore.BackupDirectory, (chosen == PoeGame.PoE2 ? "poe2" : "poe1") + ".backup.json");
        var list = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        list.Remove("install");
        File.WriteAllText(path, list.ToJsonString());
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    [InlineData(null)]
    public void The_file_tells_its_game(PoeGame? game) // WG-1, WG-5
    {
        using var install = new TestGame(Files(game));

        Assert.Equal(game, GameIndex.Check(install.IndexPath, PoeGame.PoE1).FileGame);
    }

    [Theory]
    [InlineData(PoeGame.PoE1, PoeGame.PoE2, "This is a Path of Exile 2 file. Switch to PoE 2, or choose the PoE 1 file.")]
    [InlineData(PoeGame.PoE2, PoeGame.PoE1, "This is a Path of Exile 1 file. Switch to PoE 1, or choose the PoE 2 file.")]
    public void Apply_refuses_the_other_games_file(PoeGame chosen, PoeGame file, string message) // WG-4
    {
        using var install = new TestGame(Files(file));
        var before = install.Snapshot();

        var error = Assert.Throws<WrongGameException>(() => Apply(install, chosen, Append("1", A)));

        Assert.Equal((message, file), (error.Message, error.FileGame));
        Assert.Equal(before, install.Snapshot());
        Assert.False(Directory.Exists(BackupStore.BackupDirectory));
        Apply(install, file, Append("1", A));
        Assert.Equal("a1", install.ReadText(A));
    }

    [Fact]
    public void An_install_patched_as_the_other_game_is_restored_first() // WG-6
    {
        using var install = new TestGame(Files(null));
        Apply(install, PoeGame.PoE1, Append("1", A));

        var error = Assert.Throws<WrongGameException>(() => Apply(install, PoeGame.PoE2, Append("2", B)));
        Assert.Equal("This install is patched as PoE 1. Choose PoE 1 and click Restore original first.", error.Message);

        Restore(install, PoeGame.PoE1);
        Apply(install, PoeGame.PoE2, Append("2", A));
        Restore(install, PoeGame.PoE2);
        Assert.Equal(("a", "b"), (install.ReadText(A), install.ReadText(B)));
    }

    // Patched as PoE 1, then as PoE 2, by a version that did not look at the other game's backup.
    private static void PatchAsBoth(TestGame install, bool named, string poe1File, string poe2File)
    {
        void Patch(PoeGame game, IPatch patch)
        {
            if (named) Apply(install, game, notPatched: true, patch);
            else PatchAsBefore(install, game, patch);
            install.RemoveMark();
        }
        Patch(PoeGame.PoE1, Append("1", poe1File));
        var hidden = Directory.GetFiles(BackupStore.BackupDirectory, "poe1.*").ToDictionary(f => f, File.ReadAllBytes);
        foreach (var file in hidden.Keys)
            File.Delete(file);
        Patch(PoeGame.PoE2, Append("2", poe2File));
        foreach (var (file, bytes) in hidden)
            File.WriteAllBytes(file, bytes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // 1.2.4 did not write whose backup it is
    public void Stacked_patches_come_off_in_order(bool named) // the loss this feature ends
    {
        using var install = new TestGame(Files(null));
        PatchAsBoth(install, named, A, A);
        Assert.Equal("a12", install.ReadText(A));

        if (named)
        {
            var error = Assert.Throws<WrongGameException>(() => Restore(install, PoeGame.PoE1));
            Assert.Equal("This install is patched as PoE 2. Choose PoE 2 and click Restore original first.", error.Message);
        }
        else
        {
            Assert.Equal(0, Restore(install, PoeGame.PoE1).FilesRestored); // not recognized as its own, and kept
        }
        Assert.Equal("a12", install.ReadText(A));

        Restore(install, PoeGame.PoE2);
        Assert.Equal("a1", install.ReadText(A));
        Restore(install, PoeGame.PoE1);
        Assert.Equal("a", install.ReadText(A));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Patches_on_different_files_can_be_restored_in_any_order(bool named)
    {
        using var install = new TestGame(Files(null));
        PatchAsBoth(install, named, A, B);

        Restore(install, PoeGame.PoE1);
        Restore(install, PoeGame.PoE2);

        Assert.Equal(("a", "b"), (install.ReadText(A), install.ReadText(B)));
    }

    [Theory]
    [InlineData(true)] // both backups come from 1.2.4, which did not write whose they are
    [InlineData(false)]
    public void Two_games_with_the_same_file_do_not_block_each_other(bool asBefore)
    {
        using var one = new TestGame(Files(PoeGame.PoE1));
        using var two = Beside(one, Files(PoeGame.PoE2));
        if (asBefore)
        {
            PatchAsBefore(one, PoeGame.PoE1, Append("1", A));
            PatchAsBefore(two, PoeGame.PoE2, Append("1", A));
        }
        else
        {
            Apply(one, PoeGame.PoE1, Append("1", A));
            Apply(two, PoeGame.PoE2, Append("1", A));
        }

        Apply(two, PoeGame.PoE2, Append("2", A));
        Apply(one, PoeGame.PoE1, Append("3", A));
        Assert.Equal(("a3", "a2"), (one.ReadText(A), two.ReadText(A)));
        Restore(two, PoeGame.PoE2);
        Restore(one, PoeGame.PoE1);
        Assert.Equal(("a", "a"), (one.ReadText(A), two.ReadText(A)));
    }

    [Fact]
    public void A_backup_deleted_under_the_wrong_game_still_guards()
    {
        using var install = new TestGame(Files(null));
        Apply(install, PoeGame.PoE1, Append("1", A));
        install.Backup!.DeleteOriginals();

        Assert.Throws<LostBackupException>(() => Apply(install, PoeGame.PoE2, Append("2", A)));
        Assert.Equal("a1", install.ReadText(A));
    }

    [Fact]
    public async Task The_window_offers_to_switch() // WG-2, WG-3
    {
        using var one = new TestGame(Files(PoeGame.PoE1));
        using var two = Beside(one, Files(PoeGame.PoE2));
        var window = Window(one.IndexPath, "camera");
        await window.InstallCheck;
        Assert.Null(window.WrongGameText);
        Assert.True(window.ApplyCommand.CanExecute(null));

        window.GamePath = two.IndexPath;
        await window.InstallCheck;

        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.Equal("This is a Path of Exile 2 file. Switch to PoE 2, or choose the PoE 1 file.", window.WrongGameText);
        Assert.Equal(new Notice(NoticeKind.Warning, Phrase.Raw(window.WrongGameText!)), window.Notice);
        Assert.Equal("Switch to PoE 2", window.SwitchText);

        window.SwitchToFileGameCommand.Execute(null);
        await window.InstallCheck;

        Assert.Equal((PoeGame.PoE2, two.IndexPath), (window.Game, window.GamePath));
        Assert.Equal((null, null, null), (window.WrongGameText, window.SwitchText, window.Notice));
        window.IsPoe1 = true;
        Assert.Equal(one.IndexPath, window.GamePath);
        await window.InstallCheck;
    }

    [Fact]
    public async Task The_window_restores_before_it_switches() // WG-6
    {
        using var install = new TestGame(Files(PoeGame.PoE2));
        // Patched as PoE 1 by an older version, which did not look at the tables.
        Apply(install, PoeGame.PoE2, Append("1", A));
        foreach (var file in Directory.GetFiles(BackupStore.BackupDirectory))
            File.Move(file, file.Replace("poe2", "poe1"));
        var list = Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json");
        File.WriteAllText(list, File.ReadAllText(list).Replace("poe2.zip", "poe1.zip"));
        var window = Window(install.IndexPath, "camera");
        await window.InstallCheck;

        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.Null(window.SwitchText);
        Assert.Equal("This is a Path of Exile 2 file, patched as PoE 1. Click Restore original, then switch to PoE 2.", window.WrongGameText);
        Assert.True(window.RestoreCommand.CanExecute(null));

        await window.RestoreCommand.ExecuteAsync(null);

        Assert.Equal("a", install.ReadText(A));
        Assert.Equal("Switch to PoE 2", window.SwitchText);
        window.SwitchToFileGameCommand.Execute(null);
        Assert.Equal(install.IndexPath, window.GamePath);
        window.IsPoe1 = true; // the wrong path is not kept for PoE 1
        Assert.Equal("", window.GamePath);
        await window.InstallCheck;
    }

    // A window with its own settings and logs beside the test's backups, and without the update check.
    private static MainWindowViewModel Window(string path, params string[] selected)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = path;
        settings.For(PoeGame.PoE1).Selected = [.. selected];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false);
    }
}
