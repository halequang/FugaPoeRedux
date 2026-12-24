using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Services.GitHubUpdateChecker;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A patch that found nothing: update, or wait. The KO rules are in docs/product/requirements.md.</summary>
public class KnownOutdatedTests
{
    private const string A = "metadata/a.ot", Page = "https://example.com/v1.2.6";
    private const string Today = "Nothing found for Fog: wrong game or outdated PoE Redux";

    private static readonly UpdateInfo Newer = new(true, "v1.2.6", "v1.2.5", Page), Newest = new(false, "v1.2.5", "v1.2.5", null);

    private static TestGame Game() => new(new Dictionary<string, byte[]> { [A] = Text("a") });

    private static TextPatch Lost(string name) => new(name, _ => null, A);

    private static Notice Apply(TestGame game, UpdateInfo? update, params IPatch[] patches) =>
        MainWindowViewModel.AppliedNotice(patches, game.Apply(patches), update);

    [Fact]
    public void Each_answer_gives_its_text() // KO-1 to KO-3
    {
        using var game = Game();
        string Said(UpdateInfo? update, params string[] lost) => Apply(game, update, [Append("1", A), .. lost.Select(Lost)]).Text.English.Split(" changed. ")[1];

        Assert.Equal("Fog found nothing. Version 1.2.6 is out: update", Said(Newer, "Fog"));
        Assert.Equal("Fog found nothing. No newer version is out yet", Said(Newest, "Fog"));
        Assert.Equal(Today, Said(null, "Fog"));
        Assert.Equal("Fog, Rain and Ash found nothing. Version 1.2.6 is out: update", Said(Newer, "Fog", "Rain", "Ash"));
        // The check takes such a release for an old one, but nobody knows.
        Assert.Equal(Today, Said(new(false, "nightly", "v1.2.5", null), "Fog"));
    }

    [Fact]
    public void Only_a_patch_that_found_nothing_sends_to_an_update()
    {
        using var game = Game();
        Assert.True(Apply(game, Newer, Lost("Fog")).NeedsUpdate);
        Assert.False(Apply(game, Newest, Lost("Fog")).NeedsUpdate);
        Assert.False(Apply(game, null, Lost("Fog")).NeedsUpdate);
        Assert.False(Apply(game, Newer, Append("1", A)).NeedsUpdate);

        var nothingChosen = Apply(game, Newer, Append("1", A), new UniqueItems(PoeGame.PoE1));
        Assert.False(nothingChosen.NeedsUpdate);
        Assert.EndsWith("Unique Items has nothing chosen", nothingChosen.Text);
    }

    private static MainWindowViewModel Open(TestGame game, Func<Task<UpdateInfo?>> update, List<string> opened)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        (AppSettings.FilePath, RunLog.LogDirectory) = (Path.Combine(folder, "settings.json"), Path.Combine(folder, "Logs"));
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["Fog"];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: true, checkOodle: () => null, catalog: _ => [Lost("Fog")], update: update) { Window = new Links(opened) };
    }

    [Fact]
    public async Task The_status_bar_links_to_the_new_version() // KO-1
    {
        using var game = Game();
        var opened = new List<string>();
        var window = Open(game, () => Task.FromResult<UpdateInfo?>(Newer), opened);
        await window.InstallCheck;
        await window.UpdateCheck;
        Assert.False(window.OffersUpdate); // nothing was applied yet

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.EndsWith("Fog found nothing. Version 1.2.6 is out: update", window.StatusText);
        Assert.Equal((true, StatusOffer.Update), (window.OffersUpdate, window.Offer));
        await window.UpdateCommand.ExecuteAsync(null);
        Assert.Equal([Page], opened);
    }

    [Fact]
    public async Task Apply_does_not_wait_for_the_check() // KO-3, KO-4
    {
        using var game = Game();
        var answer = new TaskCompletionSource<UpdateInfo?>();
        var asked = 0;
        var window = Open(game, () => { asked++; return answer.Task; }, []);
        await window.InstallCheck;

        await window.ApplyCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.EndsWith(Today, window.StatusText);
        Assert.False(window.OffersUpdate);
        answer.SetException(new HttpRequestException("no network"));
        await window.UpdateCheck;
        Assert.EndsWith(Today, window.StatusText);
        Assert.Equal(1, asked);
    }

    private sealed class Links(List<string> opened) : IWindowServices
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(true);
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public void Open(string pathOrUrl) => opened.Add(pathOrUrl);
    }
}
