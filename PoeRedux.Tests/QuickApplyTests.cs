using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Applying the saved choices from a shortcut. The QA rules are in docs/product/parts.</summary>
public class QuickApplyTests : IDisposable
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";
    private readonly (string Settings, string Logs, string Shortcuts, long Large) _before =
        (AppSettings.FilePath, RunLog.LogDirectory, Shortcut.Folder, Preflight.LargeBackup);

    public virtual void Dispose()
    {
        Phrase.Language = Language.English;
        (AppSettings.FilePath, RunLog.LogDirectory, Shortcut.Folder, Preflight.LargeBackup) = _before;
        (SwapStream.BeforeSwap, HeldStream.BeforeWrite, StartArguments.DataFolder) = (null, null, null);
        GC.SuppressFinalize(this);
    }

    /// <summary>The small window with a result that offers to open the app. Without its model at first, it starts no run.</summary>
    internal static Avalonia.Controls.Window Dialog()
    {
        var window = new Views.QuickApplyWindow();
        window.Opened += (_, _) => window.DataContext = new QuickApplyViewModel(PoeGame.PoE1, () => null) { Result = new Notice(NoticeKind.Error, Phrase.Raw("Why")) };
        return window;
    }

    private static TestGame Game() => new(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });

    private static void Save(string path, bool chosen = true, PoeGame game = PoeGame.PoE1, PoeGame last = PoeGame.PoE1)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings { Game = last };
        settings.For(game).Path = path;
        settings.For(game).Selected = chosen ? [Append("1", A, B).Id] : [];
        settings.Save();
    }

    private static async Task<QuickApplyViewModel> Run(PoeGame game = PoeGame.PoE1, Func<OodleProblem?>? oodle = null)
    {
        var quick = new QuickApplyViewModel(game, oodle ?? (() => null), _ => [Append("1", A, B)]);
        await quick.RunAsync();
        Assert.False(quick.IsRunning);
        return quick;
    }

    // Nothing is written, the reason shows, and the code is 1.
    private static async Task Refuses(TestGame game, string reason, PoeGame at = PoeGame.PoE1, Func<OodleProblem?>? oodle = null, RunEnd end = RunEnd.Failed)
    {
        var before = game.Snapshot();
        var quick = await Run(at, oodle);
        Assert.Equal((1, "error"), (quick.ExitCode, quick.Kind));
        Assert.Contains(reason, quick.Text);
        Assert.Equal("Error: " + quick.Text, quick.Spoken); // SP-3
        Assert.True(quick.OffersApp);
        Assert.Equal(end, RunLog.Recent()[0].End); // TL-1: also a run that did not start can be explained
        Assert.Equal(before, game.Snapshot());
    }

    [Theory] // QA-1
    [InlineData(true, null)]
    [InlineData(true, null, "--updated")]
    [InlineData(true, "PoE1", "--apply", "poe1")]
    [InlineData(true, "PoE2", "--apply", "PoE2")]
    [InlineData(false, null, "--apply")]
    [InlineData(false, null, "--apply", "poe3")]
    [InlineData(false, null, "--apply", "1")]
    [InlineData(false, null, "--apply", "poe1", "poe2")]
    [InlineData(false, null, "poe1")]
    [InlineData(false, null, "--help")]
    public void Only_known_arguments_are_taken(bool known, string? game, params string[] args)
    {
        Assert.Equal(known, StartArguments.TryRead(args, out var apply));
        Assert.Equal(game, apply?.ToString());
    }

    [Fact]
    public void The_arguments_of_a_shortcut_are_understood() // QA-1, QA-7
    {
        foreach (var game in Enum.GetValues<PoeGame>())
        {
            Assert.True(StartArguments.TryRead(StartArguments.ApplyTo(game).Split(' '), out var apply));
            Assert.Equal(game, apply);
        }
    }

    [Fact]
    public async Task After_a_game_update_it_gives_what_the_window_gives() // QA-1, QA-4
    {
        using var game = Game();
        Save(game.IndexPath);
        Assert.Equal(0, (await Run()).ExitCode);
        game.Install(new Dictionary<string, byte[]> { [A] = Text("new a"), [B] = Text("b") });

        var quick = await Run();

        Assert.Equal((0, "success"), (quick.ExitCode, quick.Kind));
        Assert.StartsWith("Applied 1 patch, 2 files changed", quick.Text);
        Assert.Equal((quick.Text, false), (quick.Spoken, quick.OffersApp));
        var after = (game.ReadText(A), game.ReadText(B));
        Assert.Equal(("new a1", "b1"), after);

        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => [Append("1", A, B)]);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(after, (game.ReadText(A), game.ReadText(B)));
        game.Restore();
        Assert.Equal(("new a", "b"), (game.ReadText(A), game.ReadText(B)));
    }

    [Fact]
    public async Task A_warning_is_a_zero_too() // QA-4
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { ["metadata/other.ot"] = Text("a") });
        Save(game.IndexPath);
        var quick = await Run();
        Assert.Equal((0, "warning"), (quick.ExitCode, quick.Kind));
        Assert.True(quick.OffersApp);
        Assert.Equal("Warning: " + quick.Text, quick.Spoken); // SP-3
    }

    [Fact]
    public async Task A_run_that_did_not_start_says_why_in_its_log()
    {
        using var game = Game();
        Save(game.IndexPath + ".gone.ggpk");
        Phrase.SystemLanguage = Language.Vietnamese;
        try { await Run(); }
        finally { Phrase.SystemLanguage = Language.English; }
        var run = Assert.Single(RunLog.Recent());
        Assert.Equal(("apply", "PoE1", RunEnd.Failed), (run.Action, run.About, run.End));
        Assert.Contains(RunLog.Read(run.Name)!, l => l.Contains("not started: 1 patches chosen, file exists: False", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_stages_are_not_announced() // SP-2
    {
        using var game = Game();
        Save(game.IndexPath);
        var quick = new QuickApplyViewModel(PoeGame.PoE1, () => null, _ => [Append("1", A, B)]);
        var said = new HashSet<string> { quick.Spoken };
        quick.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(quick.Text) or nameof(quick.Spoken)) said.Add(quick.Spoken); };
        await quick.RunAsync();
        Assert.Equal(["Working", quick.Text], said);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_opens_the_app_with_its_game_and_the_newest_choices(bool opens)
    {
        using var game = Game();
        Save(game.IndexPath, chosen: false, last: PoeGame.PoE2);
        int started = 0, closed = 0;
        var quick = new QuickApplyViewModel(PoeGame.PoE1, () => null, _ => [Append("1", A, B)], () => { started++; return opens; });
        quick.AppOpened += () => closed++;
        quick.OpenAppCommand.Execute(null); // not during the run
        Assert.Equal(0, started);
        await quick.RunAsync();
        Assert.Equal(PoeGame.PoE2, AppSettings.Load().Game);
        // PoeRedux was opened by hand meanwhile, and a choice was made there.
        var newer = AppSettings.Load();
        newer.For(PoeGame.PoE1).Selected = ["newer"];
        newer.Save();

        quick.OpenAppCommand.Execute(null);

        Assert.Equal((1, opens ? 1 : 0), (started, closed));
        var saved = AppSettings.Load();
        Assert.Equal(PoeGame.PoE1, saved.Game);
        Assert.Equal(["newer"], saved.For(PoeGame.PoE1).Selected);
    }

    [Fact]
    public async Task Opening_the_app_leaves_settings_alone_that_cannot_be_read()
    {
        using var game = Game();
        Save(game.IndexPath);
        File.WriteAllText(AppSettings.FilePath, "not json");
        var quick = new QuickApplyViewModel(PoeGame.PoE2, () => null, _ => [Append("1", A, B)], () => true);
        await quick.RunAsync();
        quick.OpenAppCommand.Execute(null);
        Assert.Equal("not json", File.ReadAllText(AppSettings.FilePath));
    }

    [Fact]
    public async Task The_window_still_opens_with_the_game_it_showed_last()
    {
        using var game = Game();
        Save(game.IndexPath, last: PoeGame.PoE2);
        Assert.Equal(0, (await Run()).ExitCode);
        Assert.Equal(PoeGame.PoE2, AppSettings.Load().Game);
    }

    [Fact]
    public async Task Without_a_patch_nothing_happens() // QA-2
    {
        using var game = Game();
        Save(game.IndexPath, chosen: false);
        await Refuses(game, "Turn on at least one patch.");
    }

    [Fact]
    public async Task Without_the_file_nothing_happens() // QA-2
    {
        using var game = Game();
        Save(game.IndexPath + ".gone.ggpk");
        await Refuses(game, "There is no file at this path.");
        Save("");
        await Refuses(game, "Choose Content.ggpk");
    }

    [Fact]
    public async Task Without_the_runtime_nothing_happens() // QA-2
    {
        using var game = Game();
        Save(game.IndexPath);
        var problem = new OodleProblem(Phrase.Raw("The runtime is missing."), NeedsRuntime: true, new DllNotFoundException());
        await Refuses(game, "The runtime is missing.", oodle: () => problem);
    }

    [Fact]
    public async Task Settings_that_cannot_be_read_are_said_and_kept() // QA-2
    {
        using var game = Game();
        Save(game.IndexPath);
        File.WriteAllText(AppSettings.FilePath, "not json");
        await Refuses(game, MainWindowViewModel.SettingsLostText);
    }

    [Fact]
    public async Task A_game_patched_as_the_other_one_is_left_alone() // QA-2
    {
        using var game = Game();
        game.Apply(Append("1", A));
        Save(game.IndexPath, game: PoeGame.PoE2);
        await Refuses(game, "This install is patched as PoE 1.", PoeGame.PoE2);
    }

    [Fact]
    public async Task Files_without_a_backup_are_left_alone() // QA-2
    {
        using var game = Game();
        Save(game.IndexPath);
        Assert.Equal(0, (await Run()).ExitCode);
        game.Backup!.DeleteOriginals();
        await Refuses(game, "erify");
    }

    [Fact]
    public async Task A_question_ends_it_and_leads_to_the_window() // QA-6
    {
        using var game = Game();
        Save(game.IndexPath);
        Preflight.LargeBackup = 1;
        await Refuses(game, "Open PoeRedux and click Apply.", end: RunEnd.Stopped);
    }

    [Fact]
    public async Task It_can_be_stopped_before_anything_is_written() // QA-8
    {
        using var game = Game();
        Save(game.IndexPath);
        var before = game.Snapshot();
        var quick = new QuickApplyViewModel(PoeGame.PoE1, () => null, _ => [Append("1", A, B)]);
        var run = Task.CompletedTask;
        await OneAtATime.Do(() =>
        {
            run = quick.RunAsync();
            Assert.True(quick.Stop());
        });
        await run;
        Assert.Equal((1, MainWindowViewModel.StoppedText.ToString()), (quick.ExitCode, quick.Text));
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task It_cannot_be_stopped_while_the_index_is_saved() // QA-8
    {
        using var game = Game();
        Save(game.IndexPath);
        var quick = new QuickApplyViewModel(PoeGame.PoE1, () => null, _ => [Append("1", A, B)]);
        quick.Model.IsBusy = true; // as in a run, where CanCancel is false from then on
        Assert.False(quick.Stop());
        Assert.Equal(MainWindowViewModel.BusyText.ToString(), quick.Text);
        quick.Model.IsBusy = false;
        await quick.RunAsync();
        Assert.Equal(0, quick.ExitCode);
    }

    [Fact]
    public async Task A_stop_that_came_too_late_does_not_hide_how_the_save_failed() // QA-8
    {
        using var game = Game();
        Save(game.IndexPath);
        var quick = new QuickApplyViewModel(PoeGame.PoE1, () => null, _ => [Append("1", A, B)]);
        void Fail()
        {
            quick.Model.CanCancel = true; // the window has not heard yet that the index is being saved
            Assert.True(quick.Stop());
            throw new IOException("The disk failed.");
        }
        SwapStream.BeforeSwap = Fail;
        HeldStream.BeforeWrite = _ => Fail();

        await quick.RunAsync();

        Assert.Equal((1, "error", false), (quick.ExitCode, quick.Kind, quick.WasStopped));
        Assert.Contains("The disk failed", quick.Text);
        Assert.DoesNotContain("No game file was changed", quick.Text);
    }

    [Fact]
    public async Task A_write_that_failed_half_way_names_the_error_and_leads_to_the_repair() // QA-3
    {
        using var game = Game();
        if (!game.IndexPath.EndsWith(".ggpk", StringComparison.Ordinal))
            return; // only an archive can be left half written
        Save(game.IndexPath);
        HeldStream.BeforeWrite = i => { if (i == 1) throw new IOException("The disk failed."); };

        var quick = await Run();

        Assert.Equal((1, "error"), (quick.ExitCode, quick.Kind));
        Assert.Contains("The disk failed", quick.Text);
        Assert.EndsWith("Open PoeRedux and click Repair the game.", quick.Text);
        Assert.DoesNotContain("Nothing was applied", quick.Text);

        HeldStream.BeforeWrite = null;
        quick = await Run(); // the next click does not start
        Assert.StartsWith("Nothing was applied.", quick.Text);
        Assert.EndsWith("Open PoeRedux and click Repair the game.", quick.Text);
    }

    [Fact]
    public async Task A_shortcut_is_not_made_for_choices_that_are_not_saved() // QA-7
    {
        using var game = Game();
        Save(game.IndexPath);
        var folder = Shortcut.Folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "Desktop")).FullName;
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => [Append("1", A, B)]);
        await window.InstallCheck;
        window.Groups.Single().Items.Single().IsSelected = false;
        File.Delete(AppSettings.FilePath);
        Directory.CreateDirectory(AppSettings.FilePath); // nothing can be written there

        for (var i = 0; i < 2; i++) // the second time the save itself says nothing any more
        {
            window.CreateShortcutCommand.Execute(null);
            Assert.StartsWith("The shortcut was not made", window.StatusText);
            Assert.Empty(Directory.GetFiles(folder));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("/no/such/desktop")]
    public async Task Without_a_desktop_no_shortcut_is_made(string desktop) // QA-7
    {
        using var game = Game();
        Save(game.IndexPath);
        Shortcut.Folder = desktop;
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => [Append("1", A, B)]);
        await window.InstallCheck;
        window.CreateShortcutCommand.Execute(null);
        Assert.Equal("The shortcut could not be made: your desktop folder was not found", window.StatusText);
    }

    [Fact]
    public void A_shortcut_of_a_test_window_stays_in_its_folder()
    {
        StartArguments.DataFolder = "/a test/data";
        Assert.Equal("--data \"/a test/data\" --apply poe2", StartArguments.ApplyTo(PoeGame.PoE2));
        Assert.Equal("--data \"/a test/data\"", StartArguments.ToOpen);
    }

    [Fact]
    public async Task The_menu_makes_a_shortcut_for_the_chosen_game() // QA-7
    {
        if (!OperatingSystem.IsWindows())
            return;
        using var game = Game();
        Save(game.IndexPath);
        var folder = Shortcut.Folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "Desktop")).FullName;
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null, catalog: _ => [Append("1", A, B)]);
        await window.InstallCheck;

        window.CreateShortcutCommand.Execute(null);
        window.CreateShortcutCommand.Execute(null); // replaces it

        var file = Assert.Single(Directory.GetFiles(folder));
        Assert.Equal("Apply PoE 1 patches.lnk", Path.GetFileName(file));
        Assert.Contains("--apply poe1", Encoding.Unicode.GetString(File.ReadAllBytes(file)) + Encoding.Unicode.GetString(File.ReadAllBytes(file)[1..]));
        Assert.Equal(NoticeKind.Success, window.Notice!.Kind);

        Shortcut.Folder = Path.Combine(folder, "gone");
        window.CreateShortcutCommand.Execute(null);
        Assert.StartsWith("The shortcut could not be made", window.StatusText);
    }
}
