using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Switching between installs from a list. The RI rules are in docs/product/requirements.md.</summary>
public class RecentInstallsTests : IAsyncDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("poeredux-recent-").FullName;
    // Made when first used: the archive tests choose the kind of game after this constructor.
    private TestGame First => field ??= new TestGame(Files());
    private TestGame Second => field ??= TestGame.Beside(First, Files());
    private MainWindowViewModel? _window;

    public RecentInstallsTests()
    {
        AppSettings.FilePath = Path.Combine(_folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder, "Logs");
    }

    public async ValueTask DisposeAsync()
    {
        if (_window is not null)
        {
            await _window.InstallSearch;
            await _window.InstallCheck;
        }
        Second.Dispose();
        First.Dispose();
        Directory.Delete(_folder, true);
        GC.SuppressFinalize(this);
    }

    private static Dictionary<string, byte[]> Files() => new() { ["a.txt"] = TestGame.Text("a"), ["b.txt"] = TestGame.Text("b") };

    private MainWindowViewModel Open()
    {
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        return _window = new MainWindowViewModel(false, null, () => null, _ => [TextPatch.Append("!", "a.txt")]);
    }

    private static async Task ApplyAsync(MainWindowViewModel window, string path)
    {
        window.GamePath = path;
        await window.InstallCheck;
        window.Groups.SelectMany(g => g.Items).Single().IsSelected = true;
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(NoticeKind.Success, window.Notice!.Kind);
    }

    private static List<string> Saved(PoeGame game = PoeGame.PoE1) => AppSettings.Load().For(game).Recent;

    [Fact]
    public async Task Two_installs_are_patched_in_turn_without_Browse() // RI-1, RI-2
    {
        var window = Open();
        await ApplyAsync(window, First.IndexPath);
        await ApplyAsync(window, Second.IndexPath);
        Assert.Equal([Second.IndexPath, First.IndexPath], Saved());

        await window.ListInstallsAsync();
        Assert.Equal([(Second.IndexPath, "in use, patched"), (First.IndexPath, "patched")], window.KnownInstalls.Select(i => (i.Path, i.Status)));

        window.UseInstallCommand.Execute(window.KnownInstalls[1]);
        Assert.Equal(First.IndexPath, window.GamePath);
        await window.InstallCheck;
        await ApplyAsync(window, window.GamePath);
        Assert.Equal([First.IndexPath, Second.IndexPath], Saved());
        Assert.Empty(Saved(PoeGame.PoE2));
    }

    [Fact]
    public async Task A_patched_install_stays_until_it_is_restored() // RI-4
    {
        var window = Open();
        await ApplyAsync(window, First.IndexPath);
        await window.ListInstallsAsync();
        var row = window.KnownInstalls.Single();
        Assert.False(row.CanForget);

        // Even when the list is older than the backup.
        await window.ForgetInstallCommand.ExecuteAsync(row with { CanForget = true });
        Assert.Equal([First.IndexPath], Saved());

        await window.RestoreCommand.ExecuteAsync(null);
        await window.ListInstallsAsync();
        row = window.KnownInstalls.Single();
        Assert.Equal((true, "in use"), (row.CanForget, row.Status));
        await window.ForgetInstallCommand.ExecuteAsync(row);
        Assert.Empty(Saved());
        Assert.Empty(window.KnownInstalls);
        Assert.Equal(First.IndexPath, window.GamePath); // it stays the chosen file
    }

    [Fact]
    public async Task A_missing_one_is_shown_and_goes_only_when_the_player_says_so() // RI-3
    {
        var window = Open();
        await ApplyAsync(window, Second.IndexPath);
        await ApplyAsync(window, First.IndexPath);
        await window.InstallCheck;
        var old = Second.IndexPath;
        Second.Move();

        await window.ListInstallsAsync();
        var row = window.KnownInstalls.Single(i => i.Path == old);
        Assert.Equal(("patched, missing", false, true), (row.Status, row.Exists, row.CanForget));
        window.UseInstallCommand.Execute(row);
        Assert.Equal(First.IndexPath, window.GamePath);
        Assert.Contains(old, Saved());

        await window.ForgetInstallCommand.ExecuteAsync(row);
        Assert.DoesNotContain(old, Saved());
        await window.ListInstallsAsync();
        Assert.DoesNotContain(window.KnownInstalls, i => i.Path == old);
        Assert.NotNull(BackupStore.Find(PoeGame.PoE1, old)); // its backup is not touched
    }

    [Fact]
    public void Five_are_kept_and_patched_ones_go_last() // RI-1, RI-4
    {
        var settings = new GameSettings();
        string At(int i) => Path.Combine(_folder, i.ToString(), "Content.ggpk");
        for (var i = 0; i < 7; i++)
            settings.Remember(At(i), p => p == At(0));
        Assert.Equal([At(6), At(5), At(4), At(3), At(0)], settings.Recent);

        settings.Remember(At(4).ToUpperInvariant(), _ => true);
        Assert.Equal(5, settings.Recent.Count);
        settings.Remember(At(8), _ => true);
        Assert.Equal(6, settings.Recent.Count); // none may go
    }

    [Fact]
    public void Installs_with_a_backup_and_found_ones_are_offered_too() // RI-2
    {
        First.Apply(TextPatch.Append("!", "a.txt")); // as with an older version, which kept no list
        FoundInstall[] found = [new(PoeGame.PoE1, "Steam", Second.IndexPath), new(PoeGame.PoE1, "Standalone", First.IndexPath), new(PoeGame.PoE2, "Steam", "C:/other/Content.ggpk")];
        var list = KnownInstalls.List(PoeGame.PoE1, [], "", found);
        Assert.Equal([(First.IndexPath, "patched", false), (Second.IndexPath, "found on this PC", false)], list.Select(i => (i.Path, i.Status, i.CanForget)));
    }

    [Fact]
    public void A_backup_that_cannot_be_read_keeps_every_install_on_the_list() // RI-4
    {
        First.Apply(TextPatch.Append("!", "a.txt"));
        foreach (var file in Directory.GetFiles(BackupStore.BackupDirectory, "*.backup.json", SearchOption.AllDirectories))
        {
            using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.False(KnownInstalls.List(PoeGame.PoE1, [First.IndexPath], "", []).Single().CanForget);
            Assert.True(KnownInstalls.MustStay(PoeGame.PoE1, First.IndexPath));
        }
    }

    [Fact]
    public void Invalid_entries_in_the_settings_are_ignored()
    {
        var good = Path.Combine(_folder, "Content.ggpk");
        File.WriteAllText(AppSettings.FilePath, new JsonObject
        {
            ["games"] = new JsonObject { ["PoE1"] = new JsonObject { ["path"] = "x", ["recent"] = new JsonArray(good, 5, "", "relative.ggpk", good, "C:\\a\0b", null) } },
        }.ToJsonString());
        Assert.Equal([good], Saved());
        Assert.Equal("x", AppSettings.Load().For(PoeGame.PoE1).Path);
    }
}
