using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Settings that could not be read, or only in part. The SR rules are in docs/product/requirements.md.</summary>
public sealed class SettingsRecoveryTests : IAsyncDisposable
{
    private const string A = "metadata/a.ot";
    private const string Broken = "{ not json";
    private static readonly string Lost = MainWindowViewModel.SettingsLostText.English;

    private readonly string _folder = Directory.CreateTempSubdirectory("poeredux-recovery-").FullName;
    private MainWindowViewModel? _window;

    public SettingsRecoveryTests()
    {
        AppSettings.FilePath = Path.Combine(_folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder, "Logs");
        BackupStore.BackupDirectory = Path.Combine(_folder, "Backups");
    }

    public async ValueTask DisposeAsync()
    {
        if (_window is not null)
        {
            await _window.InstallSearch;
            await _window.InstallCheck;
        }
        Directory.Delete(_folder, true);
    }

    private static string File_ => AppSettings.FilePath;

    private MainWindowViewModel Open(GameFinder? finder = null) =>
        _window = new MainWindowViewModel(checkForUpdate: false, finder, checkOodle: () => null);

    private static PatchItemViewModel Item(MainWindowViewModel vm, string id) => vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == id);

    private static string Logs() => !Directory.Exists(RunLog.LogDirectory) ? ""
        : string.Concat(Directory.GetFiles(RunLog.LogDirectory, "* settings *.log").Select(File.ReadAllText));

    private sealed class NoRegistry : IRegistryReader
    {
        public string? Read(string key, string value) => null;
        public IReadOnlyList<string> SubKeys(string key) => [];
    }

    // Epic's note about an install, so that the search finds this one game.
    private GameFinder FinderOf(TestGame game)
    {
        var manifests = Path.Combine(_folder, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        Directory.CreateDirectory(manifests);
        File.WriteAllText(Path.Combine(manifests, "game.item"), new JsonObject
        {
            ["DisplayName"] = "Path of Exile",
            ["InstallLocation"] = Path.GetDirectoryName(game.BundleFolder),
        }.ToJsonString());
        return new GameFinder(new NoRegistry(), _folder, Path.Combine(_folder, "Program Files"));
    }

    [Theory] // SR-1
    [InlineData(Broken)]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"game":"PoE1","game":"PoE2"}""")]
    public void A_damaged_file_is_told_and_kept(string text)
    {
        File.WriteAllText(File_, text);

        var vm = Open();

        Assert.Equal((Lost, "warning"), (vm.StatusText, vm.StatusKind));
        Assert.Equal(text, File.ReadAllText(File_ + ".unreadable"));
        Assert.Contains("error: ", Logs());
        Assert.Contains(File_, Logs());
        Assert.Null(AppSettings.SavedLanguage());
    }

    [Fact]
    public void The_player_can_change_the_language_to_read_it() // LG-1
    {
        File.WriteAllText(File_, Broken);
        var vm = Open();
        try
        {
            vm.IsVietnamese = true;
            Assert.StartsWith("Không đọc được cài đặt", vm.StatusText);
            vm.SavePendingNow();
            Assert.Equal(Broken, File.ReadAllText(File_));
        }
        finally { Phrase.Language = Language.English; }
    }

    [Fact]
    public void No_file_and_a_good_file_say_nothing() // the first start is not a loss
    {
        Assert.Null(Open().Notice);

        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        Assert.Null(Open().Notice);
        Assert.Equal("", Logs());
        Assert.False(File.Exists(File_ + ".unreadable"));
    }

    [Fact]
    public void It_is_told_once() // SR-3
    {
        File.WriteAllText(File_, Broken);
        var vm = Open();
        vm.IsPoe2 = true;
        Assert.Null(vm.Notice);
        vm.IsPoe1 = true;
        Assert.Null(vm.Notice);

        // Nothing was changed, so the file is still the damaged one, and the defaults are used again.
        Assert.Equal(Lost, Open().StatusText);

        vm = Open();
        Item(vm, "camera").IsSelected = true;
        Assert.Null(vm.Notice);
        vm.SavePendingNow();
        Assert.Null(Open().Notice);
        Assert.Equal(Broken, File.ReadAllText(File_ + ".unreadable"));
    }

    [Fact]
    public async Task Replaced_files_wait_for_it() // SR-3
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(Append("1", A));
        game.Install(new Dictionary<string, byte[]> { [A] = Text("new a") });
        File.WriteAllText(File_, Broken);

        var vm = Open(FinderOf(game));
        await vm.InstallSearch;
        await vm.InstallCheck;

        Assert.Equal(game.IndexPath, vm.GamePath);
        Assert.Equal(Lost, vm.StatusText);
        Assert.False(vm.AsksAboutReplaced);

        Item(vm, "camera").IsSelected = true;
        Assert.True(vm.AsksAboutReplaced);
        Assert.StartsWith("1 patched file was replaced", vm.StatusText);
    }

    [Fact]
    public async Task A_found_game_does_not_replace_the_old_file() // SC-5: only the player's own choice does
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        File.WriteAllText(File_, Broken);

        var vm = Open(FinderOf(game));
        await vm.InstallSearch;
        await vm.InstallCheck;
        Assert.Equal(game.IndexPath, vm.GamePath);
        vm.SavePendingNow();
        vm.SaveSettings(); // as on close

        Assert.Equal(Broken, File.ReadAllText(File_));
    }

    [Fact]
    public void An_error_takes_its_place() // SR-3
    {
        File.WriteAllText(File_, Broken);
        var vm = Open();

        vm.Notice = MainWindowViewModel.ErrorNotice(new IOException("broken"), "");

        Assert.Equal("error", vm.StatusKind);
        Item(vm, "camera").IsSelected = true;
        Assert.Equal("error", vm.StatusKind);
    }

    [Fact]
    public void One_bad_value_costs_only_itself_and_the_log_names_it() // SR-2
    {
        File.WriteAllText(File_, """
            {"game":"PoE3","language":"fr","window":{"width":-1,"height":5},"games":{"PoE1":{"path":7,"selected":["camera","minimap",5,"no-such-patch"],"patches":{
              "camera":{"zoom":"far"},
              "minimap":{"edgeOpacity":0.35,"walkableOpacity":4,"edgeColor":"red-ish"}}}}}
            """);

        var vm = Open();

        Assert.Null(vm.Notice);
        Assert.Equal(["camera", "minimap"], vm.Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Id).Order());
        var minimap = (Minimap)Item(vm, "minimap").Patch;
        Assert.Equal((0.35, Minimap.DefaultWalkableOpacity), (minimap.EdgeOpacity, minimap.WalkableOpacity));
        Assert.Equal(Camera.DefaultZoom, ((Camera)Item(vm, "camera").Patch).ZoomLevel);
        var log = Logs();
        foreach (var line in new[]
        {
            "game: \"PoE3\"", "language: \"fr\"", "window: {\"width\":-1,\"height\":5}", "PoE1 path: 7", "PoE1 selected: 5", "PoE1 unknown patch: no-such-patch",
            "PoE1 camera zoom: \"far\"", "PoE1 minimap walkableOpacity: 4", "PoE1 minimap edgeColor: \"red-ish\"",
        })
            Assert.Contains(" " + line + Environment.NewLine, log);
        Assert.DoesNotContain("edgeOpacity", log);
    }

    [Theory] // SR-2: each patch names what it leaves out, and only that
    [InlineData("color-mods", """{"groups":{"no-group":"x"},"lines":{"a":5,"b":{"on":"yes","group":"none"}}}""", "lines.a: 5", "lines.b.on: \"yes\"", "lines.b.group: \"none\"")]
    [InlineData("unique-items", """{"icon":"a b","itemIcons":{"X":"c d","Y":"Fine"},"items":["Mageblood"," ",3]}""", "icon: \"a b\"", "itemIcons.X: \"c d\"", "items: \" \"", "items: 3")]
    [InlineData("environment", """{"off":["fog","mist"],"on":"fog"}""", "off: \"mist\"", "on: \"fog\"")]
    [InlineData("monster-icons", """{"on":["all"],"monsterIcon":"Old","bossIcon":"a b"}""", "bossIcon: \"a b\"")]
    [InlineData("effects", """{"choice":"best","keep":["metadata/effects/x","elsewhere"],"hide":["metadata"],"hideOnly":1}""", "choice: \"best\"", "keep: \"elsewhere\"", "hide: \"metadata\"", "hideOnly: 1")]
    public void Each_patch_names_what_it_ignored(string id, string json, params string[] expected)
    {
        var patch = (IPatchSettings)PatchCatalog.Create(PoeGame.PoE1).Single(p => p.Id == id);
        var ignored = new List<string>();

        patch.LoadSettings(JsonNode.Parse(json)!.AsObject(), ignored.Add);

        Assert.Equal(expected.Order(StringComparer.Ordinal), ignored.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void What_the_app_saved_itself_is_never_named() // SR-2
    {
        foreach (var game in Enum.GetValues<PoeGame>())
        {
            var patches = PatchCatalog.Create(game);
            foreach (var patch in patches.OfType<SwitchPatch>())
                foreach (var s in patch.Switches)
                    if (!patch.Off.Remove(s.Id))
                        patch.Off.Add(s.Id);
            foreach (var sweep in patches.OfType<FolderSweepPatch>())
                sweep.Kept.Clear();
            patches.OfType<Camera>().Single().ZoomLevel = 9;
            var ignored = new List<string>();

            foreach (var patch in patches.OfType<IPatchSettings>())
                if (patch.SaveSettings() is { } saved)
                    patch.LoadSettings(saved, ignored.Add);

            Assert.Empty(ignored);
        }
    }

    [Fact]
    public void A_long_value_is_cut_in_the_log()
    {
        var ignored = new List<string>();
        new Camera().LoadSettings(new JsonObject { ["zoom"] = new string('x', 5000) }, ignored.Add);
        Assert.InRange(Assert.Single(ignored).Length, 50, 150);
    }
}
