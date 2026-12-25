using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Game files with the Read-only attribute. The RO rules are in docs/product/requirements.md.</summary>
public class ReadOnlyTests
{
    private const string Shaders = "shaders/minimap_visibility_pixel.hlsl";
    private const string A = "metadata/a.ot";

    private static TestGame NewGame() => new(new Dictionary<string, byte[]> { [A] = Text("a"), [Shaders] = Text("b") });

    private static bool IsReadOnly(string file) => File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly);
    private static void MakeReadOnly(string file) => File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);

    private static string[] OwnBundles(TestGame game) =>
        [.. Directory.GetFiles(Path.Combine(game.BundleFolder, "Folders"), "PoeRedux_*.bundle.bin").Order(StringComparer.Ordinal)];

    private static Dictionary<string, string> Backups() => !Directory.Exists(BackupStore.BackupDirectory) ? []
        : Directory.GetFiles(BackupStore.BackupDirectory, "*", SearchOption.AllDirectories).ToDictionary(f => f, f => BackupStore.Hash(File.ReadAllBytes(f)));

    private static async Task<MainWindowViewModel> Open(TestGame game, PoeGame poe = PoeGame.PoE1)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings { Game = poe };
        settings.For(poe).Path = game.IndexPath;
        settings.For(poe).Selected = ["camera"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await window.InstallCheck;
        return window;
    }

    [Fact]
    public void A_read_only_bundle_of_PoeRedux_stops_the_run_and_a_bundle_of_the_game_does_not() // RO-1
    {
        Assert.SkipWhen(AsArchive, "The bundles are inside Content.ggpk.");
        using var game = NewGame();
        game.Apply(Append("1", A));
        var own = OwnBundles(game);
        Assert.NotEmpty(own);
        var others = Directory.GetFiles(game.BundleFolder, "*.bundle.bin", SearchOption.AllDirectories).Except(own).ToList();
        Assert.NotEmpty(others);

        others.ForEach(MakeReadOnly);
        new Preflight(game.IndexPath, PoeGame.PoE1, restoring: false).BeforeOpening();

        MakeReadOnly(own[0]);
        var error = Assert.Throws<ReadOnlyFilesException>(() => new Preflight(game.IndexPath, PoeGame.PoE1, restoring: true).BeforeOpening());
        Assert.Equal([own[0]], error.Files);
        Assert.Equal($"{Path.GetFileName(own[0])} is read-only. Clear that in its properties, then restore again.", error.Message);

        MakeReadOnly(game.IndexPath);
        var log = new List<string>();
        error = Assert.Throws<ReadOnlyFilesException>(() => new Preflight(game.IndexPath, PoeGame.PoE1, restoring: false, log.Add).BeforeOpening());
        Assert.Equal("_.index.bin and 1 more are read-only. Clear that in their properties, then apply again.", error.Message);
        Assert.Equal(["read-only: " + game.IndexPath, "read-only: " + own[0]], log);

        Preflight.ClearReadOnly(error.Files);
        Assert.False(IsReadOnly(game.IndexPath) || IsReadOnly(own[0]));
        Assert.All(others, f => Assert.True(IsReadOnly(f)));
        others.ForEach(f => File.SetAttributes(f, FileAttributes.Normal)); // so that Windows can delete the test's folder
    }

    [Fact]
    public async Task Apply_stops_before_it_writes_and_one_click_clears_and_runs_again() // RO-2
    {
        using var game = NewGame();
        game.Apply(Append("1", A));
        var window = await Open(game);
        MakeReadOnly(game.IndexPath);
        var (files, backups) = (game.Snapshot(), Backups());

        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(("error", StatusOffer.ReadOnly), (window.StatusKind, window.Offer));
        Assert.Contains(Path.GetFileName(game.IndexPath) + " is read-only", window.StatusText);
        Assert.Equal(files, game.Snapshot());
        Assert.Equal(backups, Backups());

        await window.ClearReadOnlyCommand.ExecuteAsync(null);
        Assert.False(IsReadOnly(game.IndexPath));
        Assert.NotEqual(StatusOffer.ReadOnly, window.Offer);
        Assert.NotEqual("error", window.StatusKind);
        Assert.NotEqual(files, game.Snapshot()); // the second Apply ran: only camera is on, so the test's patch is out
    }

    [Fact]
    public async Task After_a_Restore_the_button_restores() // RO-2
    {
        using var game = NewGame();
        var original = game.Read(A);
        game.Apply(Append("1", A));
        var window = await Open(game);
        MakeReadOnly(game.IndexPath);

        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Contains("then restore again", window.StatusText);
        Assert.Equal(StatusOffer.ReadOnly, window.Offer);

        await window.ClearReadOnlyCommand.ExecuteAsync(null);
        Assert.Equal(original, game.Read(A));
        Assert.False(window.HasBackup);
    }

    [Fact]
    public async Task In_a_search_the_button_writes_the_same_round() // RO-2, FB-6
    {
        using var game = NewGame();
        game.Apply(Append("1", A));
        var window = await Open(game);
        window.StartSearchCommand.Execute(null);
        MakeReadOnly(game.IndexPath);

        await window.SearchApplyCommand.ExecuteAsync(null);
        Assert.Equal(StatusOffer.ReadOnly, window.Offer);
        Assert.False(window.SearchAsks);

        await window.ClearReadOnlyCommand.ExecuteAsync(null);
        Assert.True(window.IsSearching);
        Assert.True(window.SearchAsks); // the round is in the game
    }

    [Fact]
    public async Task The_button_goes_with_its_notice_and_never_touches_another_install() // RO-2
    {
        using var game = NewGame();
        using var other = Beside(game, new Dictionary<string, byte[]> { [A] = Text("a") });
        var window = await Open(game);
        MakeReadOnly(game.IndexPath);
        MakeReadOnly(other.IndexPath);
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(StatusOffer.ReadOnly, window.Offer);

        window.GamePath = other.IndexPath;
        await window.InstallCheck;
        Assert.NotEqual(StatusOffer.ReadOnly, window.Offer);
        await window.ClearReadOnlyCommand.ExecuteAsync(null);
        Assert.True(IsReadOnly(game.IndexPath) && IsReadOnly(other.IndexPath));
        foreach (var g in new[] { game, other })
            File.SetAttributes(g.IndexPath, FileAttributes.Normal);
    }
}
