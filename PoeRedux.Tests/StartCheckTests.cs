using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A PC on which Oodle cannot be loaded. The ST rules are in docs/product/requirements.md.</summary>
public sealed class StartCheckTests
{
    private const string A = "metadata/a.ot";
    private static readonly OodleProblem NoRuntime = OodleCheck.Run(() => throw new DllNotFoundException("0x8007007E"), () => false)!;

    [Fact]
    public void Oodle_loads_the_way_the_check_does_it() => // ST-2; the stand-in on macOS and Linux
        Assert.Null(OodleCheck.Run(OodleCheck.Load, () => false));

    [Fact]
    public void A_missing_runtime_is_told_from_a_broken_download() // ST-3
    {
        Assert.True(NoRuntime.NeedsRuntime);
        Assert.Contains("Visual C++ runtime", NoRuntime.Text);

        var broken = OodleCheck.Run(() => throw new BadImageFormatException(), () => true)!;

        Assert.False(broken.NeedsRuntime);
        Assert.Contains("Download PoeRedux again", broken.Text);
    }

    [Fact]
    public void Other_errors_are_not_hidden() =>
        Assert.Throws<InvalidOperationException>(() => OodleCheck.Run(() => throw new InvalidOperationException(), () => false));

    [Fact]
    public async Task Nothing_opens_the_game_until_it_works() // ST-3, ST-4, ST-6
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(Append("1", A));
        OodleProblem? problem = NoRuntime;
        var window = Window(game, () => problem);

        Assert.Equal((NoRuntime.Text, "error", NoRuntime.Text), (window.StatusText, window.StatusKind, window.ApplyProblem));
        Assert.True(window.NeedsRuntime);
        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.False(window.RestoreCommand.CanExecute(null));
        Assert.True(window.HasBackup); // known without the game file
        Assert.Contains("0x8007007E", File.ReadAllText(Assert.Single(Directory.GetFiles(RunLog.LogDirectory))));

        window.RetryOodleCommand.Execute(null);
        Assert.Contains("still missing", window.StatusText);
        Assert.False(window.RestoreCommand.CanExecute(null));

        problem = null;
        window.RetryOodleCommand.Execute(null);
        await window.InstallCheck;

        Assert.False(window.NeedsRuntime);
        Assert.Null(window.ApplyProblem);
        Assert.Equal("1 file patched, backed up", window.StatusText);
        Assert.True(window.ApplyCommand.CanExecute(null));
        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public async Task A_working_pc_sees_nothing_of_it()
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        var window = Window(game, () => null);
        await window.InstallCheck;

        Assert.Equal(("Game files untouched", false), (window.StatusText, window.NeedsRuntime));
        Assert.True(window.ApplyCommand.CanExecute(null));
        Assert.False(Directory.Exists(RunLog.LogDirectory));
    }

    [Fact]
    public void The_button_opens_a_page_of_microsoft_and_no_file() // ST-5
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        var opened = new Opened();
        var window = Window(game, () => NoRuntime);
        window.Window = opened;

        window.OpenRuntimePageCommand.Execute(null);

        var page = new Uri(Assert.Single(opened.Pages));
        Assert.Equal(("https", "learn.microsoft.com", ""), (page.Scheme, page.Host, Path.GetExtension(page.AbsolutePath)));
    }

    private static MainWindowViewModel Window(TestGame game, Func<OodleProblem?> check)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: check);
    }

    private sealed class Opened : IWindowServices
    {
        public List<string> Pages { get; } = [];
        public void Open(string pathOrUrl) => Pages.Add(pathOrUrl);
        public Task<string?> PickGameFileAsync(string? currentPath) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(false);
    }
}
