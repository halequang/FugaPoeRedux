using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Files the game replaced: patch them again, or accept it. The UP rules are in docs/product/requirements.md.</summary>
public class UndoneOnPurposeTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    private static Dictionary<string, byte[]> Files(string a = "a") => new() { [A] = Text(a), [B] = Text("b") };

    private static (string?, string?) Texts(TestGame game) => (game.ReadText(A), game.ReadText(B));

    private static async Task<(MainWindowViewModel Window, List<string> Asked)> Open(TestGame game, bool answer = true, bool choose = true)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = choose ? ["camera"] : [];
        settings.Save();
        var asked = new List<string>();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null) { Window = new Answers(answer, asked) };
        await window.InstallCheck;
        return (window, asked);
    }

    // a comes from an update, and b is still patched.
    private static TestGame HalfUpdated()
    {
        var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        var backup = Directory.GetFiles(BackupStore.BackupDirectory).ToDictionary(f => f, File.ReadAllBytes);
        game.Install(Files("new a"));
        game.Apply(Append("1", B));
        foreach (var (file, bytes) in backup)
            File.WriteAllBytes(file, bytes);
        return game;
    }

    [Fact]
    public async Task Leave_it_accepts_verified_files_for_good() // UP-1 to UP-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Install(Files());
        var before = game.Snapshot();
        var (window, asked) = await Open(game);
        Assert.True(window.AsksAboutReplaced);

        await window.LeaveItCommand.ExecuteAsync(null);

        Assert.Empty(asked);
        Assert.False(window.AsksAboutReplaced);
        Assert.Equal(("success", "The patches are out of the game"), (window.StatusKind, window.StatusText));
        // The bundles of the patches, which the verified game no longer uses, may go too (WI-7).
        static Dictionary<string, string> Own(Dictionary<string, string> files) => files.Where(f => !f.Key.StartsWith("Folders", StringComparison.Ordinal)).ToDictionary();
        Assert.Equal(Own(before), Own(game.Snapshot()));
        Assert.Null(game.Backup);
        var saved = AppSettings.Load().For(PoeGame.PoE1);
        Assert.Equal(["camera"], saved.Selected!);
        // Nothing is in the game any more, so the chosen patch waits (AS-5).
        Assert.Empty(saved.Applied!.Ids);
        Assert.True(window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "camera").Waits);

        var (again, _) = await Open(game);
        Assert.Equal((false, "Game files untouched"), (again.AsksAboutReplaced, again.StatusText));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leave_it_says_first_what_is_still_patched(bool answer) // UP-2, UP-3
    {
        using var game = HalfUpdated();
        var before = game.Snapshot();
        var (window, asked) = await Open(game, answer);

        await window.LeaveItCommand.ExecuteAsync(null);

        Assert.Equal([MainWindowViewModel.LeaveItQuestion(1)], asked);
        Assert.StartsWith("1 file is still patched.", asked[0]);
        Assert.Equal(("new a", answer ? "b" : "b1"), Texts(game));
        Assert.Equal(!answer, window.AsksAboutReplaced);
        if (answer)
            Assert.Equal("The patches are out of the game. Restored 1 file", window.StatusText);
        else
            Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task Without_a_click_the_notice_comes_back() // UP-6
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Install(Files());

        for (var start = 0; start < 2; start++)
        {
            var (window, _) = await Open(game);
            Assert.True(window.AsksAboutReplaced);
            Assert.Equal(MainWindowViewModel.ReplacedText(2, ReplacedBy.Launcher), window.StatusText);
        }
    }

    [Fact]
    public async Task Without_a_choice_only_Leave_it_works() // UP-7
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files());

        var (window, _) = await Open(game, choose: false);

        Assert.True(window.AsksAboutReplaced);
        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.True(window.LeaveItCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_buttons_belong_to_this_notice_only() // UP-1
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var (window, _) = await Open(game);
        Assert.False(window.AsksAboutReplaced);

        game.Install(Files());
        (window, _) = await Open(game);
        Assert.True(window.AsksAboutReplaced);
        window.IsBusy = true;
        Assert.False(window.AsksAboutReplaced);
        window.IsBusy = false;
        window.Notice = new Notice(NoticeKind.Error, Phrase.Raw("other"));
        Assert.False(window.AsksAboutReplaced);
    }

    [Fact]
    public async Task A_plain_restore_says_what_it_did_as_before()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        var (window, _) = await Open(game);

        await window.RestoreCommand.ExecuteAsync(null);

        Assert.Equal("Restored 2 files", window.StatusText);
    }

    private sealed class Answers(bool answer, List<string> asked) : IWindowServices
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel)
        {
            asked.Add(message);
            return Task.FromResult(answer);
        }
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public void Open(string pathOrUrl) { }
    }
}
