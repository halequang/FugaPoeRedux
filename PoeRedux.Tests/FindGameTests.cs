using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Finding installs from made-up launcher files. The FG rules are in docs/product/requirements.md.</summary>
public sealed class FindGameTests : IAsyncDisposable
{
    private const string Ggg = @"HKCU\SOFTWARE\GrindingGearGames\";
    private const string UninstallKey = @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly string _pc = Directory.CreateTempSubdirectory("poeredux-find-").FullName;
    private readonly FakeRegistry _registry = new();

    private MainWindowViewModel? _window;

    // Windows does not delete a file that a check of the window still has open. The setup has a check of its own.
    public async ValueTask DisposeAsync()
    {
        if (_window is not null)
        {
            await _window.InstallSearch;
            await _window.InstallCheck;
            await _window.SetupMarks;
            await _window.SetupCheck;
        }
        Directory.Delete(_pc, true);
    }

    private sealed class FakeRegistry : IRegistryReader
    {
        public Dictionary<(string Key, string Value), string> Values { get; } = [];
        public Action<string>? OnRead { get; set; }

        public string? Read(string key, string value)
        {
            OnRead?.Invoke(key);
            return Values.GetValueOrDefault((key, value));
        }

        public IReadOnlyList<string> SubKeys(string key) =>
            Values.Keys.Where(k => k.Key.StartsWith(key + @"\", StringComparison.Ordinal)).Select(k => k.Key[(key.Length + 1)..]).Distinct().ToList();
    }

    private string At(params string[] parts) => Path.Combine([_pc, .. parts]);

    private static string Write(string path, string text = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private GameFinder Finder(TimeSpan? limit = null) =>
        new(_registry, At("ProgramData"), At("Program Files")) { Limit = limit ?? TimeSpan.FromSeconds(30) };

    // Steam in _pc/Steam, with the listed libraries besides its own.
    private void Steam(params string[] libraries)
    {
        _registry.Values[(@"HKCU\SOFTWARE\Valve\Steam", "SteamPath")] = At("Steam");
        var list = string.Concat(libraries.Prepend(At("Steam")).Select((l, i) =>
            $"\t\"{i}\"\n\t{{\n\t\t\"path\"\t\t\"{l.Replace(@"\", @"\\")}\"\n\t\t\"label\"\t\t\"\"\n\t}}\n"));
        Write(At("Steam", "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n" + list + "}\n");
    }

    private static string SteamGame(string library, PoeGame game, string? folder = null)
    {
        folder ??= game == PoeGame.PoE2 ? "Path of Exile 2" : "Path of Exile";
        var id = game == PoeGame.PoE2 ? "2694490" : "238960";
        Write(Path.Combine(library, "steamapps", $"appmanifest_{id}.acf"), $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"installdir\"\t\t\"{folder}\"\n}}\n");
        return Write(Path.Combine(library, "steamapps", "common", folder, "Bundles2", "_.index.bin"));
    }

    private string EpicGame(string name, string folder, string file = "Bundles2/_.index.bin")
    {
        Write(At("ProgramData", "Epic", "EpicGamesLauncher", "Data", "Manifests", folder + ".item"),
            new JsonObject { ["DisplayName"] = name, ["InstallLocation"] = At("Epic", folder) }.ToJsonString());
        return Write(At(["Epic", folder, .. file.Split('/')]));
    }

    private string StandaloneGame(string name, string file = "Content.ggpk")
    {
        _registry.Values[(Ggg + name, "InstallLocation")] = At("GGG", name);
        return Write(At(["GGG", name, .. file.Split('/')]));
    }

    [Fact]
    public async Task Every_launcher_is_found() // FG-2
    {
        Steam(At("Library"));
        var steam1 = SteamGame(At("Steam"), PoeGame.PoE1);
        var steam2 = SteamGame(At("Library"), PoeGame.PoE2, "PoE2 renamed");
        var epic1 = EpicGame("Path of Exile", "a");
        var epic2 = EpicGame("Path of Exile 2", "b");
        EpicGame("Another game", "c");
        var own1 = StandaloneGame("Path of Exile");
        var own2 = StandaloneGame("Path of Exile 2", "Bundles2/_.index.bin");

        var found = await Finder().FindAsync();

        Assert.Equal(
        [
            new(PoeGame.PoE1, "Steam", steam1), new(PoeGame.PoE2, "Steam", steam2),
            new(PoeGame.PoE1, "Epic", epic1), new(PoeGame.PoE2, "Epic", epic2),
            new(PoeGame.PoE1, "Standalone", own1), new FoundInstall(PoeGame.PoE2, "Standalone", own2),
        ], found.Installs);
        Assert.Equal(At("Library", "steamapps", "common", "PoE2 renamed"), found.Installs[1].Folder);
        Assert.Equal(At("GGG", "Path of Exile"), found.Installs[4].Folder);
        Assert.False(found.HasErrors);
    }

    [Fact]
    public async Task Only_files_that_exist_count() // FG-3
    {
        Steam();
        File.Delete(SteamGame(At("Steam"), PoeGame.PoE1));
        // A folder that stayed after Steam removed the game.
        Write(At("Steam", "steamapps", "common", "Path of Exile 2", "Bundles2", "_.index.bin"));
        File.Delete(StandaloneGame("Path of Exile"));

        var found = await Finder().FindAsync();

        Assert.Empty(found.Installs);
        Assert.Contains(found.Notes, n => n.StartsWith("Steam: no game file in ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_uninstall_list_finds_a_client_without_its_own_key_and_nothing_twice() // FG-2
    {
        Steam();
        var steam = SteamGame(At("Steam"), PoeGame.PoE1);
        var epic = EpicGame("Path of Exile", "a");
        var own = Write(At("Games", "PoE", "Content.ggpk"));
        void Entry(string key, string folder)
        {
            _registry.Values[(UninstallKey + @"\" + key, "DisplayName")] = "Path of Exile";
            _registry.Values[(UninstallKey + @"\" + key, "InstallLocation")] = folder;
        }
        Entry("Steam App 238960", At("Steam", "steamapps", "common", "Path of Exile"));
        Entry("{epic}", At("Epic", "a"));
        Entry("{own}", At("Games", "PoE") + Path.DirectorySeparatorChar);

        var found = await Finder().FindAsync();

        Assert.Equal([("Steam", steam), ("Epic", epic), ("Standalone", own)], found.Installs.Select(i => (i.Launcher, i.Path)));

        // Without Steam's own files, its game is still found, and still called Steam's.
        _registry.Values.Remove((@"HKCU\SOFTWARE\Valve\Steam", "SteamPath"));
        found = await Finder().FindAsync();
        Assert.Contains(new FoundInstall(PoeGame.PoE1, "Steam", steam), found.Installs);
    }

    [Fact]
    public async Task An_unplugged_library_does_not_stop_the_others()
    {
        Steam(At("Unplugged"), At("Library"));
        var file = SteamGame(At("Library"), PoeGame.PoE1);

        var found = await Finder().FindAsync();

        Assert.Equal([file], found.Installs.Select(i => i.Path));
        Assert.False(found.HasErrors);
    }

    [Fact]
    public async Task Broken_files_are_skipped_and_noted() // FG-7
    {
        Steam();
        Write(At("Steam", "steamapps", "libraryfolders.vdf"), "\"libraryfolders\" { \"path\" \"C:\\");
        var steam = SteamGame(At("Steam"), PoeGame.PoE1);
        var broken = Write(At("ProgramData", "Epic", "EpicGamesLauncher", "Data", "Manifests", "0.item"), "{ not json");
        Write(At("ProgramData", "Epic", "EpicGamesLauncher", "Data", "Manifests", "1.item"), "{\"DisplayName\": 5, \"InstallLocation\": []}");
        var epic = EpicGame("Path of Exile", "2");

        var found = await Finder().FindAsync();

        Assert.Equal([steam, epic], found.Installs.Select(i => i.Path));
        Assert.True(found.HasErrors);
        Assert.Contains(found.Notes, n => n.StartsWith(broken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_missing_library_list_and_a_missing_launcher_stop_nothing() // FG-7
    {
        Steam();
        File.Delete(At("Steam", "steamapps", "libraryfolders.vdf"));
        var steam = SteamGame(At("Steam"), PoeGame.PoE1);

        var found = await Finder().FindAsync();

        Assert.Equal([steam], found.Installs.Select(i => i.Path));
        Assert.Contains("Epic: not installed", found.Notes);
    }

    [Fact]
    public async Task A_launcher_that_fails_or_hangs_leaves_the_others() // FG-7, FG-8
    {
        using var stop = new ManualResetEventSlim();
        var own = StandaloneGame("Path of Exile");
        _registry.OnRead = key =>
        {
            if (key.Contains("Valve", StringComparison.Ordinal))
                stop.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            if (key.Contains("Path of Exile 2", StringComparison.Ordinal))
                throw new UnauthorizedAccessException("no");
        };
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var found = await Finder(TimeSpan.FromSeconds(1)).FindAsync();

        stop.Set();
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20);
        Assert.Equal([own], found.Installs.Select(i => i.Path));
        Assert.Contains("Steam: gave up after 1 seconds", found.Notes);
        Assert.Contains(Ggg + "Path of Exile 2: no", found.Notes);
    }

    // The window, with its settings in this test's folder.
    private MainWindowViewModel Open(string savedPath = "", GameFinder? finder = null)
    {
        AppSettings.FilePath = At("settings.json");
        RunLog.LogDirectory = At("Logs");
        BackupStore.BackupDirectory = At("Backups");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = savedPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new OneAtATime());
        try { return _window = new MainWindowViewModel(checkForUpdate: false, finder ?? Finder()); }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
    }

    // As the window's thread does. Without it, the check of a found file can end in the middle of the search that found it.
    private sealed class OneAtATime : SynchronizationContext
    {
        private readonly Lock _lock = new();
        private Task _last = Task.CompletedTask;

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_lock)
                _last = _last.ContinueWith(_ => Run(d, state), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        private void Run(SendOrPostCallback d, object? state)
        {
            var before = Current;
            SetSynchronizationContext(this);
            try { d(state); }
            finally { SetSynchronizationContext(before); }
        }
    }

    private string[] Logs => Directory.Exists(At("Logs")) ? Directory.GetFiles(At("Logs")) : [];

    // For a game that never had a file the setup shows what was found: see FirstSetupTests.
    private string Gone => At("Gone", "Content.ggpk");

    [Fact]
    public async Task One_install_is_filled_in() // FG-1, FG-4
    {
        Steam(At("Library"));
        var file = SteamGame(At("Library"), PoeGame.PoE1);
        SteamGame(At("Library"), PoeGame.PoE2);

        var vm = Open(Gone);
        await vm.InstallSearch;

        Assert.Equal((file, "Found your Steam install of PoE 1.", false), (vm.GamePath, vm.StatusText, vm.HasInstalls));
        Assert.True(vm.ApplyCommand.CanExecute(null));
        Assert.False(Directory.Exists(At("Backups")));
        Assert.Empty(Logs);
    }

    [Fact]
    public async Task A_path_that_works_is_never_replaced() // FG-1
    {
        StandaloneGame("Path of Exile");
        var chosen = Write(At("Chosen", "Content.ggpk"));
        var asked = false;
        _registry.OnRead = _ => asked = true;

        var vm = Open(chosen);
        await vm.InstallSearch;

        Assert.Equal((chosen, false), (vm.GamePath, asked));
    }

    [Fact]
    public async Task A_path_typed_during_the_search_stays() // FG-1, FG-8
    {
        using var typed = new ManualResetEventSlim();
        StandaloneGame("Path of Exile");
        _registry.OnRead = _ => typed.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        var vm = Open();
        vm.GamePath = "typing";
        typed.Set();
        await vm.InstallSearch;

        Assert.Equal("typing", vm.GamePath);
    }

    [Fact]
    public async Task Several_installs_are_offered_and_none_is_chosen() // FG-5
    {
        Steam();
        SteamGame(At("Steam"), PoeGame.PoE1);
        var own = StandaloneGame("Path of Exile");

        var vm = Open(Gone);
        await vm.InstallSearch;

        Assert.Equal(Gone, vm.GamePath);
        Assert.Equal("Found 2 installs of PoE 1. Choose the one to patch.", vm.InstallsText);
        Assert.Equal(["Steam", "Standalone"], vm.Installs.Select(i => i.Launcher));
        Assert.False(vm.ApplyCommand.CanExecute(null));

        vm.GamePath = "typing";
        Assert.True(vm.HasInstalls);
        vm.ChooseInstallCommand.Execute(vm.Installs[1]);

        Assert.Equal((own, false), (vm.GamePath, vm.HasInstalls));
        Assert.True(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Each_game_gets_its_own_search() // FG-1
    {
        var own = StandaloneGame("Path of Exile 2");
        var vm = Open();
        await vm.InstallSearch;
        Assert.Equal("", vm.GamePath);

        vm.IsPoe2 = true;
        await vm.InstallSearch;

        Assert.Equal((own, "Found your standalone install of PoE 2."), (vm.SetupPath, vm.SetupFoundText));
    }

    [Fact]
    public async Task With_no_result_the_hint_stays_and_browse_starts_near_the_games() // FG-6, FG-7
    {
        Steam();
        Directory.CreateDirectory(At("Steam", "steamapps", "common"));
        var vm = Open();
        var window = new FakeWindow();
        vm.Window = window;
        await vm.InstallSearch;

        await vm.BrowseCommand.ExecuteAsync(null);

        Assert.StartsWith("Choose Content.ggpk", vm.PathProblem);
        Assert.Equal((false, At("Steam", "steamapps", "common")), (vm.HasInstalls, window.StartFolder));
        Assert.Contains("Epic: not installed", File.ReadAllText(Assert.Single(Logs)));

        // Later searches do not push the logs of Apply out.
        vm.IsPoe2 = true;
        await vm.InstallSearch;
        Assert.Single(Logs);
    }

    [Fact]
    public async Task A_found_file_of_the_other_game_is_offered_for_that_game() // FG-3
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { ["data/balance/stats.datc64"] = TestGame.Text("table") });
        _registry.Values[(Ggg + "Path of Exile", "InstallLocation")] = Path.GetDirectoryName(game.BundleFolder)!;

        var vm = Open(Gone);
        await vm.InstallSearch;
        await vm.InstallCheck;

        Assert.Equal(("Switch to PoE 2", false), (vm.SwitchText, vm.ApplyCommand.CanExecute(null)));
        Assert.StartsWith("This is a Path of Exile 2 file.", vm.StatusText);
    }

    private sealed class FakeWindow : IWindowServices
    {
        public string? StartFolder { get; private set; }

        public Task<string?> PickGameFileAsync(string? startFolder)
        {
            StartFolder = startFolder;
            return Task.FromResult<string?>(null);
        }

        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(false);
        public void Open(string pathOrUrl) { }
    }
}
