using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>What is in the game now. The AS rules are in docs/product/requirements.md.</summary>
public class AppliedStateTests
{
    private const string Character = "metadata/characters/character.ot";

    private static TestGame Game() => new(new Dictionary<string, byte[]>
    {
        [Character] = [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("version 2\r\nPositioned\r\n{\r\n\tteam = 1\r\n}\r\n")],
    });

    // The window on the game, with Camera on and its settings beside the backups.
    private static MainWindowViewModel Open(TestGame game, Action<GameSettings>? setUp = null)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        setUp?.Invoke(settings.For(PoeGame.PoE1));
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
    }

    private static PatchItemViewModel Row(MainWindowViewModel window, string id) => window.Groups.SelectMany(g => g.Items).Single(i => i.Id == id);

    private static CameraViewModel Camera(MainWindowViewModel window) => (CameraViewModel)Row(window, "camera").Settings;

    private static string[] Waiting(MainWindowViewModel window) => [.. window.Groups.SelectMany(g => g.Items).Where(i => i.Waits).Select(i => i.Id)];

    [Fact]
    public async Task A_changed_zoom_waits_and_going_back_clears_it() // AS-1, AS-2, AS-3
    {
        using var game = Game();
        var window = Open(game);
        await window.InstallCheck;
        Camera(window).Zoom = 2.4;

        await window.ApplyCommand.ExecuteAsync(null);
        Assert.StartsWith("Applied 1 patch", window.StatusText);
        Assert.Empty(Waiting(window));
        Assert.False(window.ApplyHighlighted);
        Assert.True(window.ApplyCommand.CanExecute(null)); // always works

        Camera(window).Zoom = 3.0;
        Assert.Equal(["camera"], Waiting(window));
        Assert.EndsWith("not applied yet", Row(window, "camera").Summary);
        Assert.True(window.ApplyHighlighted);

        Camera(window).Zoom = 2.4;
        Assert.Empty(Waiting(window));
        Assert.False(window.ApplyHighlighted);
    }

    [Fact]
    public async Task A_switch_turned_on_or_off_waits() // AS-2
    {
        using var game = Game();
        var window = Open(game);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);

        Row(window, "camera").IsSelected = false;
        Assert.Equal(["camera"], Waiting(window));
        Row(window, "camera").IsSelected = true;
        Row(window, "minimap").IsSelected = true;
        Assert.Equal(["minimap"], Waiting(window));
    }

    [Fact]
    public async Task What_was_applied_is_known_after_a_new_start() // AS-1
    {
        using var game = Game();
        var window = Open(game);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        window.SaveSettings();

        var again = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await again.InstallCheck;
        Assert.Empty(Waiting(again));
        Assert.False(again.ApplyHighlighted);
    }

    [Fact]
    public async Task Without_a_memory_no_row_makes_a_claim() // AS: a first start after updating the app
    {
        using var game = Game();
        game.Apply(Append("1", Character));
        var window = Open(game);
        await window.InstallCheck;
        Row(window, "minimap").IsSelected = true;

        Assert.Empty(Waiting(window));
        Assert.True(window.ApplyHighlighted);
    }

    [Fact]
    public async Task Another_install_makes_no_claim() // AS-1: for that install
    {
        using var game = Game();
        using var other = Beside(game, new Dictionary<string, byte[]> { [Character] = Text("x") });
        var window = Open(game);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);

        window.GamePath = other.IndexPath;
        Assert.Empty(Waiting(window));
        Assert.True(window.ApplyHighlighted);
        await window.InstallCheck; // it has the other game file open
    }

    [Fact]
    public async Task Files_the_game_replaced_make_every_applied_patch_wait() // AS-4
    {
        using var game = Game();
        var window = Open(game);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        window.SaveSettings();

        game.Install(new Dictionary<string, byte[]> { [Character] = Text("version 3") }); // a game update
        var again = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await again.InstallCheck;

        Assert.Equal(["camera"], Waiting(again));
        Assert.True(again.ApplyHighlighted);
    }

    [Fact]
    public async Task Restore_clears_what_was_remembered() // AS-5
    {
        using var game = Game();
        var window = Open(game);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);

        await window.RestoreCommand.ExecuteAsync(null);

        Assert.Equal("success", window.StatusKind);
        Assert.Equal(["camera"], Waiting(window)); // on, but not in the game any more
    }

    [Fact]
    public async Task A_failed_apply_changes_nothing() // AS-5
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = Game();
        var window = Open(game, s => s.Selected = ["camera", "minimap"]); // the test game has no minimap files
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        Camera(window).Zoom = 3.0;

        using (new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await window.ApplyCommand.ExecuteAsync(null);

        Assert.Equal("error", window.StatusKind);
        // An empty memory would make the unchanged Minimap wait too.
        Assert.Equal(["camera"], Waiting(window));
    }

    [Fact]
    public async Task A_patch_that_found_nothing_is_not_remembered_and_does_not_wait() // AS-6, AS-3
    {
        using var game = Game();
        var window = Open(game, s => s.Selected = ["camera", "minimap"]); // the test game has no minimap files
        await window.InstallCheck;

        await window.ApplyCommand.ExecuteAsync(null);
        window.SaveSettings();

        Assert.Equal(["camera"], AppSettings.Load().For(PoeGame.PoE1).Applied!.Ids);
        Assert.Empty(Waiting(window)); // applying again would not change it
        Assert.False(window.ApplyHighlighted);
        var minimap = (MinimapViewModel)Row(window, "minimap").Settings;
        minimap.EdgeOpacityPercent = minimap.EdgeOpacityPercent > 50 ? 10 : 90;
        Assert.Equal(["minimap"], Waiting(window)); // other options may find something
    }
}
