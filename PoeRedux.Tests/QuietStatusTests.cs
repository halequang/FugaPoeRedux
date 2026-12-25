using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Xml.Linq;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>
/// One place for the buttons that fit the state, and the menu for the rest. The QS rules are in
/// docs/product/requirements.md, the MN and ST rules in docs/design/ui-ux-design.md.
/// </summary>
public class QuietStatusTests
{
    private const string A = "metadata/a.ot";

    private static async Task<MainWindowViewModel> Open(TestGame game, bool patched = true, bool knowsApplied = false)
    {
        if (patched)
            game.Apply(Append("1", A));
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        if (knowsApplied)
            settings.For(PoeGame.PoE1).Applied = AppliedState.Of(game.IndexPath, PatchCatalog.Create(PoeGame.PoE1).Where(p => p.Id == "camera"));
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await window.InstallCheck;
        return window;
    }

    private static TestGame NewGame() => new(new Dictionary<string, byte[]> { [A] = Text("a") });

    private static bool[] MenuWorks(MainWindowViewModel w) =>
        [w.CheckBackupCommand.CanExecute(null), w.DeleteBackupCommand.CanExecute(null), w.ReportCommand.CanExecute(null),
            w.OpenQuestionsCommand.CanExecute(null), w.RemoveFilesCommand.CanExecute(null)];

    [Fact]
    public async Task Each_state_offers_its_own_kind_of_button() // ST-5, ST-6, QS-4
    {
        using var game = NewGame();
        var window = await Open(game);
        Assert.Equal(StatusOffer.Search, window.Offer);

        window.Notice = new Notice(NoticeKind.Warning, Phrase.Raw("Nothing found for one patch."));
        Assert.Equal(StatusOffer.Search, window.Offer);

        window.Notice = new Notice(NoticeKind.Error, Phrase.Raw("It broke."));
        Assert.Equal(StatusOffer.Report, window.Offer);

        window.IsBusy = true;
        Assert.Equal(StatusOffer.None, window.Offer);
        window.IsChecking = true;
        Assert.Equal(StatusOffer.Stop, window.Offer);
        (window.IsChecking, window.IsBusy) = (false, false);

        // Nothing works without Oodle, so that goes before everything else.
        window.OodleProblem = new OodleProblem(Phrase.Raw("Missing."), true, new DllNotFoundException());
        Assert.Equal(StatusOffer.Report, window.Offer);
    }

    [Fact]
    public async Task Without_a_patched_game_or_a_patch_nothing_is_offered() // ST-6
    {
        using var game = NewGame();
        var window = await Open(game, patched: false);
        Assert.Equal(StatusOffer.None, window.Offer);

        window.PatchedFiles = 1;
        Assert.Equal(StatusOffer.Search, window.Offer);
        foreach (var item in window.Groups.SelectMany(g => g.Items))
            item.IsSelected = false;
        Assert.Equal(StatusOffer.None, window.Offer);
    }

    [Fact]
    public async Task A_file_of_the_other_game_offers_the_switch() // ST-5
    {
        using var game = NewGame();
        var window = await Open(game, patched: false);
        window.FileGame = PoeGame.PoE2;
        Assert.Equal((StatusOffer.SwitchGame, "Switch to PoE 2"), (window.Offer, window.SwitchText));
    }

    [Fact]
    public async Task Replaced_files_offer_only_Apply_again_and_Leave_it() // ST-5, ST-6
    {
        using var game = NewGame();
        game.Apply(Append("1", A));
        game.Install(new Dictionary<string, byte[]> { [A] = Text("a") });
        var window = await Open(game, patched: false);
        Assert.Equal(StatusOffer.Replaced, window.Offer);
    }

    [Fact]
    public async Task A_crash_of_the_last_start_offers_only_the_report() // ST-5, ST-6
    {
        using var game = NewGame();
        await Open(game);
        RunLog.Crash(new InvalidOperationException("Boom"));
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await window.CrashCheck;
        await window.InstallCheck; // it can hold the game file open after the crash check is done
        Assert.Equal(("warning", StatusOffer.Report), (window.StatusKind, window.Offer));
    }

    [Fact]
    public async Task The_window_hears_when_the_offer_changes()
    {
        using var game = NewGame();
        var window = await Open(game);
        var seen = window.Offer;
        window.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(window.Offer)) seen = window.Offer; };
        window.IsBusy = true;
        Assert.Equal(StatusOffer.None, seen);
        window.IsChecking = true;
        Assert.Equal(StatusOffer.Stop, seen);
        (window.IsChecking, window.IsBusy) = (false, false);
        Assert.Equal(StatusOffer.Search, seen);
        window.Notice = new Notice(NoticeKind.Error, Phrase.Raw("It broke."));
        Assert.Equal(StatusOffer.Report, seen);
    }

    [Fact]
    public async Task The_menu_says_why_an_item_is_off() // MN-2
    {
        using var game = NewGame();
        var window = await Open(game, patched: false);
        Assert.Equal([false, false, true, true, true], MenuWorks(window));
        Assert.All([window.CheckTip, window.DeleteTip], t => Assert.Equal((string)MainWindowViewModel.NoBackupText, t));

        window.PatchedFiles = 1;
        Assert.Equal([true, true, true, true, true], MenuWorks(window));

        window.IsBusy = true;
        Assert.Equal([false, false, false, true, false], MenuWorks(window));
        Assert.All([window.CheckTip, window.DeleteTip, window.ReportTip, window.RemoveTip], t => Assert.Equal((string)MainWindowViewModel.BusyText, t));
    }

    [Fact]
    public async Task A_search_turns_off_what_could_break_it_and_the_menu_hears_it() // MN-2
    {
        using var game = NewGame();
        var window = await Open(game);
        var heard = 0;
        window.CheckBackupCommand.CanExecuteChanged += (_, _) => heard++;
        window.RemoveFilesCommand.CanExecuteChanged += (_, _) => heard++;

        window.StartSearchCommand.Execute(null);
        Assert.True(window.IsSearching);

        Assert.True(heard >= 2);
        Assert.Equal([false, false, true, true, false], MenuWorks(window));
        Assert.All([window.CheckTip, window.DeleteTip, window.RemoveTip], t => Assert.Equal((string)MainWindowViewModel.SearchingText, t));
        Assert.Equal(StatusOffer.None, window.Offer);
    }

    [Fact]
    public async Task Apply_is_quiet_when_nothing_waits_and_still_works() // ST-7
    {
        using var game = NewGame();
        var window = await Open(game);
        Assert.True(window.ApplyHighlighted); // the app does not know what is in the game

        window = await Open(game, patched: false, knowsApplied: true);
        Assert.False(window.ApplyHighlighted);
        Assert.True(window.ApplyCommand.CanExecute(null));
        Assert.Equal(StatusOffer.Search, window.Offer);
    }

    [Fact]
    public void Every_action_is_in_the_window_once_and_Delete_is_not_first() // MN-1, QS-2, QS-3
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "PoeRedux.Shell", "Views", "MainWindow.axaml")))
            folder = folder.Parent!;
        var view = XDocument.Load(Path.Combine(folder.FullName, "PoeRedux.Shell", "Views", "MainWindow.axaml"));
        string[] Commands(string element) =>
            [.. view.Descendants().Where(e => e.Name.LocalName == element).Select(e => ((string?)e.Attribute("Command"))?.Split(' ', '}')[1] ?? "")];

        // The last line has no command: it only says when patches were last applied (LR-4).
        Assert.Equal(["CheckBackupCommand", "DeleteBackupCommand", "ShowProfilesCommand", "CopyChoicesCommand", "UndoCopyCommand", "ReportCommand", "CreateShortcutCommand", "CheckVersionCommand", "ShowLogsCommand", "OpenQuestionsCommand", "RemoveFilesCommand", "AboutCommand", ""], Commands("MenuItem"));
        var buttons = Commands("Button");
        Assert.DoesNotContain("DeleteBackupCommand", buttons);
        Assert.All(["StopCheckCommand", "OpenRuntimePageCommand", "RetryOodleCommand", "LeaveItCommand", "OpenReleasesCommand", "SwitchToFileGameCommand",
            "AskForErrorCommand", "RestoreCommand"], c => Assert.Single(buttons, b => b == c));
    }
}
