using System.Xml.Linq;
using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A button that is off says why. The WO rules are in docs/product/requirements.md.</summary>
public class WhyOffTests
{
    private const string A = "metadata/a.ot";

    // The window on the game, or on no game, with the given patches on and its settings beside the backups.
    private static MainWindowViewModel Open(TestGame? game, params string[] on)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game?.IndexPath ?? "";
        settings.For(PoeGame.PoE1).Selected = [.. on];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
    }

    [Fact]
    public async Task Without_a_game_file_nothing_is_called_untouched() // WO-4, WO-2
    {
        Directory.CreateDirectory(BackupStore.BackupDirectory);
        var window = Open(null, "camera");
        await window.InstallCheck;

        Assert.Equal(MainWindowViewModel.ChooseGameText, window.StatusText);
        Assert.Equal(window.PathProblem, window.ApplyTip);
        Assert.Equal(window.ApplyTip, window.TryTip); // off for the same reason
        Assert.Equal(window.PathProblem, window.RestoreTip);
        Assert.Equal(MainWindowViewModel.NoBackupText, window.DeleteTip);
    }

    [Fact]
    public async Task All_off_on_a_patched_game_says_how_to_take_patches_out() // WO-2, WO-3
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(Append("1", A));
        var window = Open(game);
        await window.InstallCheck;

        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.Equal(MainWindowViewModel.NoPatchText + MainWindowViewModel.TakeOutText, window.ApplyTip);
        Assert.True(window.RestoreCommand.CanExecute(null));
        Assert.Equal("Deletes the originals and frees less than 1 MB. Restore original will no longer work.", window.DeleteTip);
    }

    [Fact]
    public async Task All_off_on_an_untouched_game_only_asks_for_a_patch() // WO-2, WO-3
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        var window = Open(game);
        await window.InstallCheck;

        Assert.Equal("Game files untouched", window.StatusText);
        Assert.Equal(MainWindowViewModel.NoPatchText, window.ApplyTip);
        Assert.Equal(MainWindowViewModel.NothingToRestoreText, window.RestoreTip);
        Assert.Equal(MainWindowViewModel.NoBackupText, window.DeleteTip);
    }

    [Fact]
    public async Task A_button_that_works_has_no_reason_and_turning_a_patch_on_updates_it() // WO-2
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        var window = Open(game);
        await window.InstallCheck;
        var changed = new List<string?>();
        window.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        window.Groups.SelectMany(g => g.Items).First(i => i.Id == "camera").IsSelected = true;

        Assert.True(window.ApplyCommand.CanExecute(null));
        Assert.Null(window.ApplyTip);
        Assert.Contains(nameof(MainWindowViewModel.ApplyTip), changed);
    }

    [Fact]
    public async Task While_the_app_works_every_button_says_so() // WO-2: the first reason
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(Append("1", A));
        var window = Open(game, "camera");
        await window.InstallCheck;

        window.IsBusy = true;

        Assert.Equal(MainWindowViewModel.BusyText, window.ApplyTip);
        Assert.Equal(MainWindowViewModel.BusyText, window.RestoreTip);
        Assert.Equal(MainWindowViewModel.BusyText, window.DeleteTip);
    }

    [Theory]
    [InlineData("ApplyCommand", "ApplyTip")]
    [InlineData("TryCommand", "TryTip")]
    [InlineData("RestoreCommand", "RestoreTip")]
    [InlineData("DeleteBackupCommand", "DeleteTip")]
    [InlineData("CheckBackupCommand", "CheckTip")] // MN-2, also the next two
    [InlineData("ReportCommand", "ReportTip")]
    [InlineData("RemoveFilesCommand", "RemoveTip")]
    [InlineData("CheckVersionCommand", "VersionTip")]
    [InlineData("ShowLogsCommand", "LogsTip")]
    public void The_reason_shows_while_off_and_is_read_aloud(string command, string tip) // WO-1, WO-5
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "PoeRedux.Shell", "Views", "MainWindow.axaml")))
            folder = folder.Parent!;
        var view = XDocument.Load(Path.Combine(folder.FullName, "PoeRedux.Shell", "Views", "MainWindow.axaml"));
        var buttons = view.Descendants().Where(e => e.Name.LocalName is "Button" or "MenuItem" && (string?)e.Attribute("Command") == $"{{Binding {command}}}").ToList();

        Assert.NotEmpty(buttons); // Apply also has "Apply again" after a game update
        Assert.All(buttons, button =>
        {
            Assert.Equal($"{{Binding {tip}}}", (string?)button.Attribute("ToolTip.Tip"));
            Assert.Equal("True", (string?)button.Attribute("ToolTip.ShowOnDisabled"));
            Assert.Equal($"{{Binding {tip}}}", (string?)button.Attribute("AutomationProperties.HelpText"));
        });
    }
}
