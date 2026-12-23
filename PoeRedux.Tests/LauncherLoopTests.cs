using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Whether an update or the launcher replaced the patched files. The LL rules are in docs/product/requirements.md.</summary>
public class LauncherLoopTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    private static Dictionary<string, byte[]> Files(string a = "a") => new() { [A] = Text(a), [B] = Text("b") };

    private static ReplacedBy Why(TestGame game)
    {
        var check = GameIndex.Check(game.IndexPath, PoeGame.PoE1);
        Assert.True(check.Replaced > 0);
        return check.ReplacedBy;
    }

    private static async Task<(MainWindowViewModel Window, List<string> Opened)> Open(TestGame game)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        var opened = new List<string>();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null) { Window = new Links(opened) };
        await window.InstallCheck;
        return (window, opened);
    }

    [Fact]
    public async Task The_launcher_is_named_first_and_the_loop_the_second_time() // LL-3, LL-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files());

        var (window, _) = await Open(game);
        Assert.Equal("Your launcher put its own files back, or they were verified.", window.StatusText);
        Assert.Equal((true, false), (window.AsksAboutReplaced, window.OffersReleases));

        game.Apply(Append("1", A));
        game.Install(Files());

        (window, var opened) = await Open(game);
        Assert.StartsWith("Your launcher undoes the patches each time.", window.StatusText);
        Assert.Equal((true, true), (window.AsksAboutReplaced, window.OffersReleases));
        window.OpenReleasesCommand.Execute(null);
        Assert.Equal([MainWindowViewModel.ReleasesPage], opened);

        await window.LeaveItCommand.ExecuteAsync(null);
        Assert.False(window.OffersReleases);
        game.Apply(Append("1", A));
        game.Install(Files());
        Assert.Equal(ReplacedBy.Launcher, Why(game)); // the player accepted it, so the count starts again
    }

    [Fact]
    public async Task An_update_is_named_and_starts_the_count_again() // LL-2
    {
        using var game = new TestGame(Files());
        for (var i = 0; i < 2; i++)
        {
            game.Apply(Append("1", A));
            game.Install(Files());
        }
        Assert.Equal(ReplacedBy.LauncherAgain, Why(game));

        game.Install(Files("changed")); // another size
        var (window, _) = await Open(game);
        Assert.Equal("1 patched file was replaced by a game update. Apply again.", window.StatusText);
        Assert.False(window.OffersReleases);

        game.Apply(Append("1", A));
        game.Install(Files("changed"));
        Assert.Equal(ReplacedBy.Launcher, Why(game));

        game.Install(Files("changed"), new() { ["metadata/new.ot"] = Text("new") }); // a new bundle
        Assert.Equal(ReplacedBy.Update, Why(game));
    }

    [Fact]
    public void Only_an_apply_after_a_replacement_counts()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Apply(Append("2", A, B)); // other options, nothing replaced
        Assert.Equal(0, game.Backup!.PutBack);

        game.Install(Files());
        Assert.Equal(ReplacedBy.Launcher, Why(game));
        Assert.Equal(ReplacedBy.Launcher, Why(game)); // another start is not another round
        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(PatchStage.Saving), Append("1", A)));
        Assert.Equal(ReplacedBy.Launcher, Why(game));

        game.Apply(Append("1", A));
        game.Apply(Append("2", A)); // and options may change without losing the count
        Assert.Equal(1, game.Backup!.PutBack);
    }

    [Fact]
    public void The_fingerprint_leaves_out_what_PoeRedux_writes() // LL-1
    {
        using var game = new TestGame(Files());
        string Now() => GameIndex.Use(game.IndexPath, false, BundleList.Fingerprint);
        var before = Now();

        game.Apply(Append("1", A));
        Assert.Equal((before, before), (Now(), game.Backup!.GameBundles));
        game.Apply(Append(" and much more", A, B));
        Assert.Equal(before, Now());
        game.Restore();
        Assert.Equal(before, Now());
    }

    [Fact]
    public async Task A_backup_of_an_older_version_makes_no_claim() // LL-2
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var file = Directory.GetFiles(BackupStore.BackupDirectory, "*.backup.json").Single();
        var list = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.True(list.Remove("gameBundles"));
        list.Remove("putBack");
        File.WriteAllText(file, list.ToJsonString());
        game.Install(Files());

        var (window, _) = await Open(game);
        Assert.Equal("1 patched file was replaced, probably by a game update. Apply again.", window.StatusText);

        game.Apply(Append("1", A));
        game.Install(Files());
        Assert.Equal(ReplacedBy.Launcher, Why(game));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public async Task The_log_has_the_fingerprint_and_the_count(string? bundles) // LL-6
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        if (bundles is not null)
        {
            var file = Directory.GetFiles(BackupStore.BackupDirectory, "*.backup.json").Single();
            var list = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            list["gameBundles"] = bundles;
            File.WriteAllText(file, list.ToJsonString());
        }
        var known = game.Backup!.GameBundles!;
        var (window, _) = await Open(game);

        await window.RestoreCommand.ExecuteAsync(null);

        var log = File.ReadAllText(Directory.GetFiles(RunLog.LogDirectory).Single());
        Assert.Contains($"game bundles at the last apply: {known[..Math.Min(12, known.Length)]}, put back without an update: 0", log);
        Assert.Contains("result: restored 1", log);
    }

    [Fact]
    public async Task The_log_of_an_apply_has_the_new_count() // LL-6
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files());
        var (window, _) = await Open(game);

        await window.ApplyCommand.ExecuteAsync(null);

        var log = File.ReadAllText(Directory.GetFiles(RunLog.LogDirectory).Single());
        var bundles = game.Backup!.GameBundles![..12];
        Assert.Contains($"game bundles at the last apply: {bundles}, put back without an update: 0", log);
        Assert.Contains($"game bundles: {bundles}, put back without an update: 1", log);
    }

    private sealed class Links(List<string> opened) : IWindowServices
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(true);
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public void Open(string pathOrUrl) => opened.Add(pathOrUrl);
    }
}
