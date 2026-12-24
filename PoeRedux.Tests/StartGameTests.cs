using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>Starting the game after an Apply or Restore. The LN rules are in docs/product/window-additions.md.</summary>
public class StartGameTests
{
    private const string PoE1 = "238960", PoE2 = "2694490";
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    private sealed class Opened : IWindowServices
    {
        public List<string> Links { get; } = [];
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(true);
        public void Open(string pathOrUrl) => Links.Add(pathOrUrl);
    }

    private static TestGame SteamGame()
    {
        var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });
        game.MoveToSteam(PoE1);
        return game;
    }

    private static List<IPatch> Patches() => [new TextPatch("a", text => text + "!", A), new TextPatch("b", text => text + "!", B)];

    private static async Task<(MainWindowViewModel Window, Opened Opened)> Open(TestGame game, Func<List<IPatch>>? patches = null)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["a", "b"];
        settings.Save();
        var opened = new Opened();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => (patches ?? Patches)()) { Window = opened };
        await Ready(window);
        return (window, opened);
    }

    private static async Task Ready(MainWindowViewModel window)
    {
        await window.InstallCheck;
        await window.StartCheck;
    }

    [Fact]
    public async Task It_is_offered_after_an_Apply_and_a_Restore_beside_the_help() // LN-1, LN-3
    {
        using var game = SteamGame();
        var (window, opened) = await Open(game);
        Assert.False(window.OffersStart); // nothing ran yet
        window.StartGameCommand.Execute(null);

        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal((true, true, "Start PoE 1"), (window.OffersStart, window.OffersHelp, window.StartText));
        Assert.Empty(opened.Links); // never by itself

        window.StartGameCommand.Execute(null);
        Assert.Equal(["steam://rungameid/238960"], opened.Links);

        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Equal((true, false), (window.OffersStart, window.OffersHelp));
        window.StartGameCommand.Execute(null);
        Assert.Equal(2, opened.Links.Count);
    }

    [Fact]
    public async Task It_is_not_offered_after_an_error_or_a_cancel() // LN-1
    {
        using var game = SteamGame();
        var (window, opened) = await Open(game);

        var run = window.ApplyCommand.ExecuteAsync(null);
        Assert.False(window.OffersStart);
        var stopped = window.StopRunAsync();
        await run;
        await stopped;
        Assert.Equal(MainWindowViewModel.StoppedText, window.Notice?.Text);
        Assert.False(window.OffersStart);

        File.WriteAllBytes(game.IndexPath, [1, 2, 3]);
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal((NoticeKind.Error, false), (window.Notice?.Kind, window.OffersStart));
        window.StartGameCommand.Execute(null);
        Assert.Empty(opened.Links);
    }

    [Theory]
    [InlineData(true, true)] // one patch is in the game
    [InlineData(false, false)] // none is
    public async Task With_a_warning_it_is_offered_when_something_was_applied(bool oneWorks, bool offered) // LN-1
    {
        using var game = SteamGame();
        var (window, _) = await Open(game, () => [new TextPatch("a", text => oneWorks ? text + "!" : null, A), new TextPatch("b", _ => null, B)]);
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal((NoticeKind.Warning, offered), (window.Notice?.Kind, window.OffersStart));
    }

    [Fact]
    public async Task What_the_state_needs_goes_first() // LN-1, ST-5
    {
        using var game = SteamGame();
        var (window, _) = await Open(game);
        await window.ApplyCommand.ExecuteAsync(null);
        await window.RestoreCommand.ExecuteAsync(null); // a patched game offers no switch

        window.FileGame = PoeGame.PoE2;
        Assert.Equal((StatusOffer.SwitchGame, false), (window.Offer, window.OffersStart));
        window.FileGame = PoeGame.PoE1;
        Assert.True(window.OffersStart);

        window.OodleProblem = new OodleProblem(Phrase.Raw("Missing."), true, new DllNotFoundException());
        Assert.False(window.OffersStart);
    }

    [Fact]
    public async Task An_install_of_another_launcher_has_no_button() // LN-2
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });
        var (window, opened) = await Open(game);
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal((NoticeKind.Success, null, false), (window.Notice?.Kind, window.StartLink, window.OffersStart));
        window.StartGameCommand.Execute(null);
        Assert.Empty(opened.Links);
    }

    [Fact]
    public async Task Another_file_is_looked_at_anew() // LN-2
    {
        using var game = SteamGame();
        var (window, _) = await Open(game);
        await window.ApplyCommand.ExecuteAsync(null);
        using var other = Beside(game, new Dictionary<string, byte[]> { [A] = Text("a") });

        window.GamePath = other.IndexPath;
        Assert.False(window.OffersStart);
        await Ready(window);
        Assert.Null(window.StartLink);
    }

    [Theory]
    [InlineData(PoeGame.PoE1, PoE1, null, "steam://rungameid/238960")]
    [InlineData(PoeGame.PoE2, PoE2, null, "steam://rungameid/2694490")]
    [InlineData(PoeGame.PoE1, PoE1, "path of exile", "steam://rungameid/238960")]
    [InlineData(PoeGame.PoE2, PoE1, null, null)] // Steam has only the other game here
    [InlineData(PoeGame.PoE1, PoE1, "Another folder", null)] // a copy beside the one that Steam starts
    public void Steam_is_asked_only_for_the_install_that_it_lists(PoeGame game, string appId, string? listed, string? link) // LN-2, LN-3
    {
        using var install = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        install.MoveToSteam(appId, listed);
        Assert.Equal(link, GameFinder.SteamLink(game, install.IndexPath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Content.ggpk")]
    [InlineData("/Content.ggpk")]
    [InlineData("a\0b")]
    public void A_path_without_Steam_gives_no_link(string path) => Assert.Null(GameFinder.SteamLink(PoeGame.PoE1, path)); // LN-2

    [Fact]
    public async Task The_search_for_a_bad_patch_offers_it_in_each_round() // LN-4
    {
        using var game = SteamGame();
        var (window, opened) = await Open(game);
        await window.ApplyCommand.ExecuteAsync(null);
        window.StartSearchCommand.Execute(null);
        Assert.Equal((false, false), (window.OffersStart, window.OffersRoundStart)); // the round is not in the game yet

        await window.SearchApplyCommand.ExecuteAsync(null);
        Assert.Equal((false, true), (window.OffersStart, window.OffersRoundStart)); // one button, not two
        window.StartGameCommand.Execute(null);
        Assert.Equal(["steam://rungameid/238960"], opened.Links);

        await window.ProblemThereCommand.ExecuteAsync(null);
        Assert.True(window.SearchAsks);
        Assert.True(window.OffersRoundStart);

        window.StopSearchCommand.Execute(null);
        Assert.Equal((false, false), (window.OffersStart, window.OffersRoundStart));
    }
}
