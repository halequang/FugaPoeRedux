using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Services.GitHubUpdateChecker;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Looking for a new version from the menu. The CU rules are in docs/product/window-additions.md.</summary>
public class CheckNowTests
{
    private const string A = "metadata/a.ot";
    private const string NoAnswer = "GitHub did not say if there is a new version. Check your connection or try again later";
    private static readonly UpdateInfo Newer = new(true, "v1.2.6", "v1.2.5", "https://example.com/v1.2.6"), Newest = new(false, "v1.2.5", "v1.2.5", null);

    private static TestGame NewGame() => new(new Dictionary<string, byte[]> { [A] = Text("a") });

    private static async Task<MainWindowViewModel> Open(TestGame game, Func<Task<UpdateInfo?>> answer, bool atStart = false, OodleProblem? oodle = null)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        (AppSettings.FilePath, RunLog.LogDirectory) = (Path.Combine(folder, "settings.json"), Path.Combine(folder, "Logs"));
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["Fog"];
        settings.Save();
        var window = new MainWindowViewModel(atStart, checkOodle: () => oodle, catalog: _ => [new TextPatch("Fog", s => s + "1", A)], update: answer);
        await window.InstallCheck;
        return window;
    }

    private static Func<Task<UpdateInfo?>> Says(UpdateInfo? update) => () => Task.FromResult(update);

    [Fact]
    public async Task Each_answer_is_told() // CU-2
    {
        using var game = NewGame();
        async Task<MainWindowViewModel> Ask(Func<Task<UpdateInfo?>> answer)
        {
            var window = await Open(game, answer);
            await window.CheckVersionCommand.ExecuteAsync(null);
            return window;
        }

        var newest = await Ask(Says(Newest));
        Assert.Equal(("This is the newest version, 1.2.5", "success", null), (newest.StatusText, newest.StatusKind, newest.UpdateText));

        var newer = await Ask(Says(Newer));
        Assert.Equal(("Version 1.2.6 is out", "success", "Update 1.2.6"), (newer.StatusText, newer.StatusKind, newer.UpdateText));
        Assert.Equal(StatusOffer.Update, newer.Offer);

        // No release at all, a release without a version, and no network.
        foreach (var answer in new[] { Says(null), Says(new(false, "nightly", "v1.2.5", null)), () => throw new HttpRequestException("no network") })
        {
            var none = await Ask(answer);
            Assert.Equal((NoAnswer, "warning", null), (none.StatusText, none.StatusKind, none.UpdateText));
            Assert.True(none.CheckVersionCommand.CanExecute(null));
        }
    }

    [Fact]
    public async Task The_look_at_the_start_stays_silent() // CU-2
    {
        using var game = NewGame();
        foreach (var answer in new[] { Says(null), Says(Newest), Says(Newer), () => throw new HttpRequestException("no network") })
        {
            var window = await Open(game, answer, atStart: true);
            await window.UpdateCheck;
            Assert.Null(window.Notice);
        }
    }

    [Fact]
    public async Task It_is_off_during_a_run_and_while_it_looks() // CU-3
    {
        using var game = NewGame();
        var answer = new TaskCompletionSource<UpdateInfo?>();
        var window = await Open(game, () => answer.Task, atStart: true);
        Assert.Equal((false, "Looking for a new version…"), (window.CheckVersionCommand.CanExecute(null), window.VersionTip));

        var heard = 0;
        window.CheckVersionCommand.CanExecuteChanged += (_, _) => heard++;
        answer.SetResult(Newest);
        await window.UpdateCheck;
        Assert.True(heard > 0);
        Assert.True(window.CheckVersionCommand.CanExecute(null));

        window.IsBusy = true;
        Assert.Equal((false, (string)MainWindowViewModel.BusyText), (window.CheckVersionCommand.CanExecute(null), window.VersionTip));
    }

    [Fact]
    public async Task A_late_answer_does_not_cover_the_result_of_a_run()
    {
        using var game = NewGame();
        var answer = new TaskCompletionSource<UpdateInfo?>();
        var window = await Open(game, () => answer.Task);
        var asked = window.CheckVersionCommand.ExecuteAsync(null);
        Assert.Equal("Looking for a new version…", window.StatusText);

        await window.ApplyCommand.ExecuteAsync(null);
        var result = window.StatusText;
        Assert.StartsWith("Applied 1 patch", result);
        answer.SetResult(Newer);
        await asked;

        Assert.Equal((result, "Update 1.2.6"), (window.StatusText, window.UpdateText));
    }

    [Fact]
    public async Task The_question_about_replaced_files_stays() // UP-1
    {
        using var game = NewGame();
        game.Apply(Append("1", A));
        game.Install(new Dictionary<string, byte[]> { [A] = Text("a") });
        var answers = new Queue<UpdateInfo?>([Newest, Newer, null]);
        var window = await Open(game, () => Task.FromResult(answers.Dequeue()));
        var question = window.StatusText;
        Assert.Equal(StatusOffer.Replaced, window.Offer);

        // Again and again: the answers do not pile up.
        foreach (var text in new[] { "This is the newest version, 1.2.5", "Version 1.2.6 is out", NoAnswer })
        {
            await window.CheckVersionCommand.ExecuteAsync(null);
            Assert.Equal(($"{text}. {question}", StatusOffer.Replaced, "warning"), (window.StatusText, window.Offer, window.StatusKind));
        }
        Assert.Equal("Update 1.2.6", window.UpdateText); // no answer takes nothing back
    }

    [Fact]
    public async Task A_release_that_was_taken_back_is_no_longer_offered()
    {
        using var game = NewGame();
        var answers = new Queue<UpdateInfo?>([Newer, Newest]);
        var window = await Open(game, () => Task.FromResult(answers.Dequeue()));
        await window.CheckVersionCommand.ExecuteAsync(null);
        await window.CheckVersionCommand.ExecuteAsync(null);
        Assert.Equal((null, "This is the newest version, 1.2.5"), (window.UpdateText, window.StatusText));
    }

    [Fact]
    public async Task Without_Oodle_the_answer_is_told_before_the_problem()
    {
        using var game = NewGame();
        var window = await Open(game, Says(Newest), oodle: new OodleProblem(Phrase.Raw("Missing."), true, new DllNotFoundException()));
        await window.CheckVersionCommand.ExecuteAsync(null);
        Assert.Equal(("This is the newest version, 1.2.5. Missing.", "error", StatusOffer.Report), (window.StatusText, window.StatusKind, window.Offer));
    }
}
