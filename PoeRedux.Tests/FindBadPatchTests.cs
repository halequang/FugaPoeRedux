using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>The search for the patch that breaks the game, in the window and on a game. The FB rules are in docs/product/requirements.md.</summary>
public class FindBadPatchTests
{
    private const int Count = 6;
    private static readonly string[] Ids = [.. Enumerable.Range(1, Count).Select(i => "p" + i)];

    private static string FileOf(string id) => $"metadata/{id}.ot";

    private static Dictionary<string, byte[]> Files(string content = "x") => Ids.ToDictionary(FileOf, _ => Text(content));

    // Each patch marks its own file, so the files tell which patches are in the game.
    private static List<IPatch> Patches() => [.. Ids.Select(id => new TextPatch(id, text => text + "!", FileOf(id))), new Idle()];

    private sealed class Idle : IPatch
    {
        public string Id => "idle";
        public string Name => Id;
        public string Description => Id;
        public bool NothingChosen => true;
        public void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan) { }
    }

    private static string[] InGame(TestGame game) => [.. Ids.Where(id => game.ReadText(FileOf(id))!.EndsWith('!'))];

    private static string[] On(MainWindowViewModel window) => [.. window.Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Id).Order()];

    private static readonly string[] All = [.. Ids.Append("idle").Order()];

    private static async Task<MainWindowViewModel> Reopen()
    {
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => Patches());
        await window.InstallCheck;
        return window;
    }

    // A window on a game that has every patch.
    private static async Task<MainWindowViewModel> Open(TestGame game)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = [.. All];
        settings.Save();
        var window = await Reopen();
        Assert.NotEqual(StatusOffer.Search, window.Offer); // nothing is patched
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(StatusOffer.Search, window.Offer);
        return window;
    }

    // The search with all patches in the game again.
    private static async Task<MainWindowViewModel> OpenSearch(TestGame game)
    {
        var window = await Open(game);
        window.StartSearchCommand.Execute(null);
        Assert.Equal("Apply again", window.SearchApplyText);
        await window.SearchApplyCommand.ExecuteAsync(null);
        Assert.True(window.SearchAsks);
        return window;
    }

    private static Task Answer(MainWindowViewModel window, bool there) => (there ? window.ProblemThereCommand : window.ProblemGoneCommand).ExecuteAsync(null);

    [Theory]
    [InlineData("p1")]
    [InlineData("p4")]
    [InlineData("p6")]
    public async Task The_bad_patch_is_named_and_left_off(string bad) // FB-2, FB-3, FB-4, FB-6, FB-10
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        Assert.DoesNotContain("idle", window.Search!.Chosen);

        await Answer(window, there: true);
        Assert.Empty(InGame(game));
        for (var round = 0; !window.SearchFound; round++)
        {
            Assert.InRange(round, 0, 10);
            Assert.Equal(window.Search!.Testing, InGame(game));
            Assert.Equal(All, On(window));
            Assert.Equal(All, AppSettings.Load().For(PoeGame.PoE1).Selected!.Order());
            Assert.Equal("Finding the patch: round " + window.Search.Round, window.StatusText);
            await Answer(window, InGame(game).Contains(bad));
        }

        Assert.Equal($"The problem comes with {bad} and is gone without it.", window.SearchText);
        window.LeaveOffCommand.Execute(null);

        Assert.Equal(All.Where(id => id != bad), On(window));
        Assert.Equal(Ids.Where(id => id != bad), InGame(game));
        Assert.Equal((false, $"{bad} is off.", false), (window.IsSearching, window.StatusText, window.ApplyHighlighted));
        Assert.Null(AppSettings.Load().For(PoeGame.PoE1).Search);
    }

    [Fact]
    public async Task A_round_that_was_cancelled_is_offered_again() // CA-2, CA-5
    {
        using var game = new TestGame(Files());
        var window = await Open(game);
        window.StartSearchCommand.Execute(null);
        var before = game.Snapshot();

        var round = window.SearchApplyCommand.ExecuteAsync(null);
        var stopped = window.StopRunAsync();
        await round;
        await stopped;

        Assert.Equal(before, game.Snapshot());
        Assert.Equal((true, false, "Apply again"), (window.IsSearching, window.SearchAsks, window.SearchApplyText));
        Assert.Equal(MainWindowViewModel.StoppedText, window.Notice?.Text);
        await window.SearchApplyCommand.ExecuteAsync(null);
        Assert.True(window.SearchAsks);
    }

    [Fact]
    public async Task A_problem_without_patches_is_not_ours() // FB-2
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        await Answer(window, true);
        await Answer(window, true);

        Assert.False(window.IsSearching);
        Assert.Equal("The problem does not come from PoeRedux: it is there without patches too. Click Apply to put your choices into the game.", window.StatusText);
        Assert.Equal(All, On(window));
        Assert.Empty(InGame(game));
    }

    [Fact]
    public async Task Verifying_the_files_may_be_enough() // FB-1
    {
        using var game = new TestGame(Files());
        var window = await Open(game);
        window.StartSearchCommand.Execute(null);
        game.Install(Files()); // verified, as the panel asks
        await window.SearchApplyCommand.ExecuteAsync(null);
        await Answer(window, false);

        Assert.Equal(("success", "Good. Verifying the game files and applying again was enough."), (window.StatusKind, window.StatusText));
        Assert.Equal(Ids, InGame(game));
    }

    [Fact]
    public async Task Two_patches_are_not_blamed_alone() // FB-5
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        for (var round = 0; window.IsSearching; round++)
        {
            Assert.InRange(round, 0, 10);
            Assert.False(window.SearchFound);
            await Answer(window, InGame(game) is var now && now.Contains("p2") && now.Contains("p5"));
        }
        Assert.StartsWith("More than one patch is involved, so none can be named.", window.StatusText);
        Assert.Equal(All, On(window));
    }

    [Fact]
    public async Task Not_sure_asks_again_and_Stop_keeps_the_choices() // FB-3, FB-6
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        await Answer(window, true);
        await Answer(window, false);
        var before = InGame(game);
        Assert.Equal(3, before.Length);

        await window.NotSureCommand.ExecuteAsync(null);
        Assert.Contains("Play a little longer", window.SearchText);
        Assert.Equal((3, true), (window.Search!.Round, window.SearchAsks));
        Assert.Equal(before, InGame(game));

        window.StopSearchCommand.Execute(null);
        Assert.Equal("The search was stopped. Click Apply to put your choices into the game.", window.StatusText);
        Assert.Equal(All, On(window));
        Assert.True(window.ApplyHighlighted);
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(Ids, InGame(game));
    }

    [Fact]
    public async Task It_goes_on_after_a_restart() // FB-7, FB-8
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        await Answer(window, true);
        await Answer(window, false);
        window.SaveSettings();

        var again = await Reopen();
        Assert.Equal(("Finding the patch: round 3", true), (again.StatusText, again.SearchAsks));
        Assert.Equal((false, false, false, false), (again.CanChoose, again.ApplyCommand.CanExecute(null), again.DeleteBackupCommand.CanExecute(null), again.BrowseCommand.CanExecute(null)));
        Assert.Equal(MainWindowViewModel.SearchingText, again.ApplyTip);

        Assert.True(again.RestoreCommand.CanExecute(null));
        await again.RestoreCommand.ExecuteAsync(null);
        Assert.False(again.IsSearching);
        Assert.Empty(InGame(game));
        Assert.Equal(All, On(again));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // noticed when the app opens
    public async Task An_update_starts_it_over(bool reopened) // FB-9
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        await Answer(window, true);
        await Answer(window, false);
        game.Install(Files("a longer file"));

        if (reopened)
            window = await Reopen();
        else
            await Answer(window, true);

        Assert.Equal("The game was updated, so the search starts over.", window.StatusText);
        Assert.Equal((SearchStep.Again, 1, "Apply again"), (window.Search!.Step, window.Search.Round, window.SearchApplyText));
        Assert.Empty(InGame(game));
        await window.SearchApplyCommand.ExecuteAsync(null);
        Assert.Equal(Ids, InGame(game));
    }

    [Fact]
    public async Task An_update_while_no_patch_is_in_counts_too() // FB-9: there is no backup then
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        await Answer(window, true);
        game.Install(Files("a longer file"));
        await Answer(window, false);
        Assert.Equal((SearchStep.Again, "warning"), (window.Search!.Step, window.StatusKind));
    }

    [Fact]
    public async Task Files_the_launcher_put_back_repeat_the_round()
    {
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        await Answer(window, true);
        await Answer(window, false);
        game.Install(Files());

        await Answer(window, false);

        Assert.Equal((3, "Apply this round"), (window.Search!.Round, window.SearchApplyText));
        await window.SearchApplyCommand.ExecuteAsync(null);
        Assert.Equal((true, 3), (window.SearchAsks, InGame(game).Length));
    }

    [Fact]
    public async Task A_round_that_cannot_be_written_can_be_tried_again()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = new TestGame(Files());
        var window = await OpenSearch(game);
        await Answer(window, true);
        using (new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Answer(window, false);

        Assert.Equal(("error", "Apply this round"), (window.StatusKind, window.SearchApplyText));
        Assert.Empty(InGame(game));
        await window.SearchApplyCommand.ExecuteAsync(null);
        Assert.Equal((true, 3), (window.SearchAsks, InGame(game).Length));
    }
}
