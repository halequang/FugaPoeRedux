using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>
/// The game, then its file. The WZ and HD rules are in docs/design/ui-ux-design.md, the SW rules in
/// docs/product/requirements.md.
/// </summary>
public sealed class FirstSetupTests : IAsyncDisposable
{
    private readonly string _pc = Directory.CreateTempSubdirectory("poeredux-setup-").FullName;
    private readonly (string Settings, string Logs, string Backups) _before = (AppSettings.FilePath, RunLog.LogDirectory, BackupStore.BackupDirectory);
    private readonly Registry _registry = new();
    private MainWindowViewModel? _window;
    private readonly List<MainWindowViewModel> _windows = [];

    public FirstSetupTests()
    {
        AppSettings.FilePath = At("settings.json");
        RunLog.LogDirectory = At("Logs");
        BackupStore.BackupDirectory = At("Backups");
    }

    public async ValueTask DisposeAsync()
    {
        // Windows does not delete a file that a check still has open, and a test can open several windows.
        foreach (var window in _windows)
        {
            await window.InstallSearch;
            await window.InstallCheck;
            await window.SetupMarks;
            await window.SetupCheck;
        }
        Phrase.Language = Language.English;
        (AppSettings.FilePath, RunLog.LogDirectory, BackupStore.BackupDirectory) = _before;
        Directory.Delete(_pc, true);
    }

    private sealed class Registry : IRegistryReader
    {
        public Dictionary<(string Key, string Value), string> Values { get; } = [];
        public ManualResetEventSlim? Wait { get; set; }

        public string? Read(string key, string value)
        {
            Wait?.Wait(TimeSpan.FromSeconds(20));
            return Values.GetValueOrDefault((key, value));
        }

        public IReadOnlyList<string> SubKeys(string key) => [];
    }

    private string At(params string[] parts) => Path.Combine([_pc, .. parts]);

    private static string Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    private static string FolderOf(PoeGame game) => game == PoeGame.PoE2 ? "Path of Exile 2" : "Path of Exile";

    private string Steam(PoeGame game)
    {
        _registry.Values[(@"HKCU\SOFTWARE\Valve\Steam", "SteamPath")] = At("Steam");
        var id = game == PoeGame.PoE2 ? "2694490" : "238960";
        Write(At("Steam", "steamapps", "libraryfolders.vdf"));
        File.WriteAllText(At("Steam", "steamapps", $"appmanifest_{id}.acf"), $"\"AppState\"\n{{\n\t\"installdir\"\t\t\"{FolderOf(game)}\"\n}}\n");
        return Write(At("Steam", "steamapps", "common", FolderOf(game), "Bundles2", "_.index.bin"));
    }

    private string Standalone(PoeGame game)
    {
        _registry.Values[(@"HKCU\SOFTWARE\GrindingGearGames\" + FolderOf(game), "InstallLocation")] = At("Own", FolderOf(game));
        return Write(At("Own", FolderOf(game), "Content.ggpk"));
    }

    private static TestGame GameFile(PoeGame game) =>
        new(new Dictionary<string, byte[]> { [(game == PoeGame.PoE2 ? "data/balance/" : "data/") + "stats.datc64"] = TestGame.Text("table") });

    private async Task<MainWindowViewModel> Open(Func<OodleProblem?>? checkOodle = null)
    {
        _window = new MainWindowViewModel(checkForUpdate: false, new GameFinder(_registry, At("ProgramData"), At("Program Files")) { Limit = TimeSpan.FromSeconds(30) }, checkOodle);
        _windows.Add(_window);
        if (_registry.Wait is null)
            await _window.InstallSearch;
        return _window;
    }

    private static void Save(params (PoeGame Game, string Path)[] files)
    {
        var settings = new AppSettings();
        foreach (var (game, path) in files)
        {
            settings.For(game).Path = path;
            settings.For(game).Selected = ["camera"];
        }
        settings.Save();
    }

    private static string SavedPath(PoeGame game) => AppSettings.Load().For(game).Path;

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public async Task Two_clicks_lead_to_the_patches_with_the_one_install(PoeGame game) // WZ-1, WZ-2, SW-5
    {
        var file = Steam(game);
        var vm = await Open();
        Assert.Equal((SetupStep.Game, "", false), (vm.SetupStep, vm.GamePath, vm.ShowsGameSwitch));

        vm.ChooseGameCommand.Execute(game); // the first click
        await vm.InstallSearch;

        var install = Assert.Single(vm.SetupInstalls);
        Assert.Equal((true, file, $"Found your Steam install of {WrongGameException.ShortName(game)}."), (install.IsChosen, vm.SetupPath, vm.SetupFoundText));
        Assert.Equal((SetupStep.File, ""), (vm.SetupStep, vm.GamePath));
        Assert.True(vm.ContinueSetupCommand.CanExecute(null));

        vm.ContinueSetupCommand.Execute(null); // the second

        Assert.Equal((false, game, file, "Steam"), (vm.ShowsSetup, vm.Game, vm.GamePath, vm.LauncherText));
        Assert.False(vm.IsBusy);
        Assert.False(Directory.Exists(At("Backups")));
        Assert.Equal(0, new FileInfo(file).Length);
        vm.SavePendingNow();
        Assert.False((await Open()).ShowsSetup);
        Assert.Null(_window!.LauncherText); // a saved path is not searched for (HD-4)
    }

    private static readonly Dictionary<string, byte[]> _files = new() { ["metadata/a.ot"] = TestGame.Text("a") };

    // Step 2 with the Steam install, which nobody patched, and game as the standalone one.
    private async Task<List<bool>> MarksBeside(TestGame game)
    {
        Steam(PoeGame.PoE1);
        _registry.Values[(@"HKCU\SOFTWARE\GrindingGearGames\" + FolderOf(PoeGame.PoE1), "InstallLocation")] = Path.GetDirectoryName(game.BundleFolder)!;
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        await vm.InstallSearch;
        await vm.SetupMarks;
        Assert.Equal(game.IndexPath, vm.SetupInstalls[1].Install.Path);
        return [.. vm.SetupInstalls.Select(i => i.IsPatched)];
    }

    [Fact]
    public async Task Only_the_patched_install_is_marked() // SW-6, SW-7
    {
        using var game = new TestGame(_files);
        Assert.Equal([false, false], await MarksBeside(game));

        game.Apply(TextPatch.Append("1", "metadata/a.ot"));
        Assert.Equal([false, true], await MarksBeside(game));
        Assert.Equal([null, "Patched with PoeRedux"], _window!.SetupInstalls.Select(i => i.Mark));
        Assert.Equal("", _window.SetupPath); // a mark is no choice

        game.Restore();
        Assert.Equal([false, false], await MarksBeside(game));
        game.Apply(TextPatch.Append("2", "metadata/a.ot"));
        Assert.Equal([false, true], await MarksBeside(game));
    }

    [Fact]
    public async Task A_backup_without_a_patched_file_is_no_mark() // SW-6
    {
        using var game = new TestGame(_files);
        game.Apply(TextPatch.Append("1", "metadata/a.ot"));
        var list = Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json");
        var json = JsonNode.Parse(File.ReadAllText(list))!;
        foreach (var (_, entry) in json["files"]!.AsObject())
            entry!["written"] = new JsonArray();
        File.WriteAllText(list, json.ToJsonString());

        Assert.NotNull(game.Backup);
        Assert.Equal([false, false], await MarksBeside(game));
    }

    [Fact]
    public async Task The_mark_comes_from_the_backup_list_alone() // SW-8
    {
        using var game = new TestGame(_files);
        game.Apply(TextPatch.Append("1", "metadata/a.ot"));
        File.WriteAllText(game.IndexPath, "no game file");
        var backup = Directory.GetFiles(BackupStore.BackupDirectory).ToDictionary(f => f, File.ReadAllBytes);

        Assert.Equal([false, true], await MarksBeside(game));

        Assert.Equal(backup, Directory.GetFiles(BackupStore.BackupDirectory).ToDictionary(f => f, File.ReadAllBytes));
    }

    [Fact]
    public void An_unreadable_backup_says_nothing_and_hides_no_other() // SW-7
    {
        using var first = new TestGame(_files);
        using var second = TestGame.Beside(first, _files);
        first.Apply(TextPatch.Append("1", "metadata/a.ot"));
        second.Apply(TextPatch.Append("1", "metadata/a.ot"));
        string[] both = [first.IndexPath, second.IndexPath];
        Assert.Equal(both.Order(), BackupStore.PatchedAmong(PoeGame.PoE1, both).Order());
        Assert.Empty(BackupStore.PatchedAmong(PoeGame.PoE2, both));

        foreach (var file in Directory.GetFiles(BackupStore.BackupDirectory, "poe1.backup.json*"))
            File.WriteAllText(file, "damaged");
        Assert.Equal([second.IndexPath], BackupStore.PatchedAmong(PoeGame.PoE1, both));
    }

    [Fact]
    public async Task Of_several_none_is_chosen() // WZ-2
    {
        var steam = Steam(PoeGame.PoE1);
        var own = Standalone(PoeGame.PoE1);
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);

        Assert.Equal([steam, own], vm.SetupInstalls.Select(i => i.Install.Path));
        Assert.Equal(("", false, false), (vm.SetupPath, vm.SetupInstalls.Any(i => i.IsChosen), vm.HasInstalls));
        Assert.Equal("Found 2 installs of PoE 1. Choose the one to patch.", vm.SetupFoundText);
        Assert.False(vm.ContinueSetupCommand.CanExecute(null));

        vm.SetupInstalls[1].IsChosen = true;
        Assert.Equal((own, false), (vm.SetupPath, vm.SetupInstalls[0].IsChosen));
        vm.SetupPath = steam; // typed
        Assert.Equal([true, false], vm.SetupInstalls.Select(i => i.IsChosen));
        Assert.True(vm.ContinueSetupCommand.CanExecute(null));
    }

    [Fact]
    public async Task With_none_the_player_browses() // WZ-2, SW-3
    {
        var file = Write(At("Elsewhere", "Content.ggpk"));
        _registry.Wait = new ManualResetEventSlim();
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        Assert.Equal("Looking for your installs…", vm.SetupFoundText);
        _registry.Wait.Set();
        await vm.InstallSearch;
        Assert.Equal(("No install found. Browse for the game file.", null), (vm.SetupFoundText, vm.SetupProblem));

        vm.Window = new PickingWindow(file);
        await vm.BrowseCommand.ExecuteAsync(null);

        Assert.Equal((file, "", null), (vm.SetupPath, vm.GamePath, vm.SetupFoundText));
        vm.ContinueSetupCommand.Execute(null);
        Assert.Equal((file, null), (vm.GamePath, vm.LauncherText)); // HD-4
    }

    [Fact]
    public async Task A_typed_path_is_not_replaced_by_the_search() // WZ-2
    {
        Steam(PoeGame.PoE1);
        _registry.Wait = new ManualResetEventSlim();
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        vm.SetupPath = "typing";
        _registry.Wait.Set();
        await vm.InstallSearch;

        Assert.Equal(("typing", false), (vm.SetupPath, Assert.Single(vm.SetupInstalls).IsChosen));
    }

    [Theory]
    [InlineData("notes.txt", "This is not Content.ggpk or _.index.bin.")]
    [InlineData("Content.ggpk", "There is no file at this path.")]
    public async Task What_is_wrong_with_a_file_is_said(string name, string problem) // WZ-4
    {
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        vm.SetupPath = At(name);

        Assert.Equal(problem, vm.SetupProblem);
        Assert.False(vm.ContinueSetupCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_file_of_the_other_game_goes_to_that_game_with_one_click() // WZ-4, HD-3
    {
        using var game = GameFile(PoeGame.PoE2);
        var before = File.ReadAllBytes(game.IndexPath);
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        vm.SetupPath = game.IndexPath;
        await vm.SetupCheck;

        Assert.Equal(("This is a Path of Exile 2 file. Switch to PoE 2, or choose the PoE 1 file.", "Switch to PoE 2"), (vm.SetupProblem, vm.SetupSwitchText));
        Assert.False(vm.ContinueSetupCommand.CanExecute(null));

        vm.SwitchSetupGameCommand.Execute(null);
        await vm.InstallCheck;

        Assert.Equal((PoeGame.PoE2, game.IndexPath, false, null), (vm.Game, vm.GamePath, vm.ShowsSetup, vm.WrongGameText));
        vm.SavePendingNow();
        Assert.Equal(("", game.IndexPath), (SavedPath(PoeGame.PoE1), SavedPath(PoeGame.PoE2)));
        Assert.Equal(before, File.ReadAllBytes(game.IndexPath));
    }

    [Fact]
    public async Task The_right_game_is_no_problem() // WZ-4
    {
        using var game = GameFile(PoeGame.PoE1);
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        vm.SetupPath = game.IndexPath;
        await vm.SetupCheck;
        Assert.Equal((PoeGame.PoE1, null, null), (vm.SetupFileGame, vm.SetupProblem, vm.SetupSwitchText));
        Assert.True(vm.ContinueSetupCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_file_from_1_2_4_needs_no_setup() // WZ-1
    {
        var file = Write(At("Game", "Content.ggpk"));
        // As 1.2.4 wrote it, without what came later.
        File.WriteAllText(AppSettings.FilePath, new JsonObject
        {
            ["game"] = "PoE1",
            ["games"] = new JsonObject { ["PoE1"] = new JsonObject { ["path"] = file, ["selected"] = new JsonArray("camera") } },
        }.ToJsonString());

        var vm = await Open();

        Assert.Equal((false, file, 1), (vm.ShowsSetup, vm.GamePath, vm.SelectedCount));
    }

    [Fact]
    public async Task A_saved_file_that_is_gone_keeps_the_choices_in_view() // WZ-1, SW-1
    {
        Save((PoeGame.PoE1, At("Unplugged", "Content.ggpk")));
        var vm = await Open();
        Assert.Equal((false, 1, "There is no file at this path."), (vm.ShowsSetup, vm.SelectedCount, vm.ApplyTip));

        var own = Standalone(PoeGame.PoE1);
        vm = await Open(); // the search runs as before
        Assert.Equal((false, own, "Found your standalone install of PoE 1.", "Standalone"), (vm.ShowsSetup, vm.GamePath, vm.StatusText, vm.LauncherText));
    }

    [Fact]
    public async Task Settings_that_cannot_be_read_do_not_open_it() // SW-1, SC-5: nobody knows whether there was a file
    {
        File.WriteAllText(AppSettings.FilePath, "{ broken");
        var vm = await Open();
        Assert.False(vm.ShowsSetup);
        Assert.Equal(MainWindowViewModel.SettingsLostText.ToString(), vm.StatusText);
    }

    [Fact]
    public async Task Looking_around_shows_the_patches_without_a_file() // SW-2
    {
        Steam(PoeGame.PoE1);
        var vm = await Open();
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);

        vm.LookAroundCommand.Execute(null);
        vm.IsBalanced = true;

        Assert.Equal((false, "", "Balanced turned on. Now choose the game file."), (vm.ShowsSetup, vm.GamePath, vm.StatusText));
        Assert.False(vm.ApplyCommand.CanExecute(null));
        Assert.StartsWith("Choose Content.ggpk", vm.ApplyTip);

        // It does not come back with each switch of game, but at the next start.
        vm.IsPoe2 = true;
        Assert.Equal(SetupStep.File, vm.SetupStep);
        vm.IsPoe1 = true;
        Assert.False(vm.ShowsSetup);
        Assert.True((await Open()).ShowsSetup);
    }

    [Fact]
    public async Task Changing_the_game_is_one_click_when_it_has_a_file() // HD-1
    {
        var (one, two) = (Write(At("1", "Content.ggpk")), Write(At("2", "Content.ggpk")));
        Save((PoeGame.PoE1, one), (PoeGame.PoE2, two));
        var vm = await Open();
        vm.IsPoe2 = true;
        Assert.Equal((false, two), (vm.ShowsSetup, vm.GamePath));

        Save((PoeGame.PoE1, one));
        vm = await Open();
        vm.IsPoe2 = true;
        Assert.Equal((SetupStep.File, true, "Step 2 of 2 · Path of Exile 2"), (vm.SetupStep, vm.ShowsGameSwitch, vm.FileStepText));
        vm.LeaveSetupCommand.Execute(null);
        Assert.Equal(SetupStep.Game, vm.SetupStep);
        Assert.False(vm.LeaveSetupCommand.CanExecute(null)); // Escape has nowhere to go
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        Assert.Equal((false, one), (vm.ShowsSetup, vm.GamePath));
    }

    [Fact]
    public async Task Change_and_back_leave_everything_as_it_was() // SW-4
    {
        var file = Write(At("Mine", "Content.ggpk"));
        var other = Standalone(PoeGame.PoE1);
        Save((PoeGame.PoE1, file));
        var vm = await Open();
        await vm.InstallCheck;
        Assert.True(vm.ApplyCommand.CanExecute(null));
        var (saved, status) = (File.ReadAllText(AppSettings.FilePath), vm.StatusText);

        vm.ChangeFileCommand.Execute(null);
        await vm.InstallSearch;

        Assert.Equal((SetupStep.File, file, false, "Path of Exile 1"), (vm.SetupStep, vm.SetupPath, vm.OffersLookAround, vm.FileStepText));
        Assert.False(vm.ApplyCommand.CanExecute(null)); // Ctrl+Enter
        vm.SetupInstalls[0].IsChosen = true;
        Assert.Equal((other, file), (vm.SetupPath, vm.GamePath));

        vm.LeaveSetupCommand.Execute(null);
        vm.SavePendingNow();

        Assert.Equal((false, file, 1, status), (vm.ShowsSetup, vm.GamePath, vm.SelectedCount, vm.StatusText));
        Assert.Equal(saved, File.ReadAllText(AppSettings.FilePath));
        Assert.True(vm.ApplyCommand.CanExecute(null));

        vm.ChangeFileCommand.Execute(null);
        Assert.Equal(file, vm.SetupPath); // not the one that was left
        vm.SetupPath = other;
        vm.ContinueSetupCommand.Execute(null);
        Assert.Equal((false, other), (vm.ShowsSetup, vm.GamePath));
    }

    [Fact]
    public async Task Continue_with_the_same_file_only_closes_it() // SW-4
    {
        var file = Write(At("Mine", "Content.ggpk"));
        Save((PoeGame.PoE1, file));
        var vm = await Open();
        vm.ChangeFileCommand.Execute(null);
        vm.ContinueSetupCommand.Execute(null);
        Assert.Equal((false, file, false), (vm.ShowsSetup, vm.GamePath, vm.SavePending));
    }

    [Fact]
    public async Task A_missing_runtime_comes_before_the_steps() // WZ-5
    {
        OodleProblem? problem = new(Phrase.Raw("The runtime is missing."), true, new DllNotFoundException());
        var file = Steam(PoeGame.PoE1);
        var vm = await Open(() => problem);

        Assert.Equal((true, false, false), (vm.ShowsSetupProblem, vm.ShowsGameStep, vm.ShowsFileStep));
        Assert.Equal((true, true, "The runtime is missing."), (vm.NeedsRuntime, vm.CanRetryOodle, vm.StatusText));

        problem = null;
        vm.RetryOodleCommand.Execute(null);

        Assert.Equal((false, true), (vm.ShowsSetupProblem, vm.ShowsGameStep));
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        vm.ContinueSetupCommand.Execute(null);
        Assert.Equal(file, vm.GamePath);
    }

    [Fact]
    public async Task The_language_can_be_changed_in_every_step() // WZ-6
    {
        Steam(PoeGame.PoE1);
        var vm = await Open();
        var told = 0;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == "") told++; };

        vm.IsVietnamese = true;
        Assert.Equal((1, SetupStep.Game), (told, vm.SetupStep));
        vm.ChooseGameCommand.Execute(PoeGame.PoE1);
        Assert.Equal(("Bước 2 / 2 · Path of Exile 1", "Đã tìm thấy bản Steam của PoE 1."), (vm.FileStepText, vm.SetupFoundText));
        vm.IsEnglish = true;
        Assert.Equal((2, SetupStep.File, "Step 2 of 2 · Path of Exile 1"), (told, vm.SetupStep, vm.FileStepText));
    }

    [Fact]
    public async Task The_tooltip_has_all_of_the_path() // HD-2
    {
        var gone = At("Gone", "Content.ggpk");
        Save((PoeGame.PoE1, gone));
        var vm = await Open();
        Assert.Equal((gone, gone + Environment.NewLine + "There is no file at this path."), (vm.PathText, vm.PathTip));
        Write(gone);
        Assert.Equal(gone, (await Open()).PathTip);
    }

    private sealed class PickingWindow(string file) : IWindowServices
    {
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(file);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(false);
        public void Open(string pathOrUrl) { }
    }
}
