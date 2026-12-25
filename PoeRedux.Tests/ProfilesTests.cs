using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Named sets of choices. The PF rules are in docs/product/requirements.md.</summary>
public sealed class ProfilesTests : IAsyncDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "poeredux-profiles-" + Guid.NewGuid().ToString("N"));
    private readonly TimeSpan _delay = MainWindowViewModel.SaveDelay;
    private MainWindowViewModel? _window;

    public ProfilesTests()
    {
        Directory.CreateDirectory(_folder);
        AppSettings.FilePath = Path.Combine(_folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder, "Logs");
        BackupStore.BackupDirectory = Path.Combine(_folder, "Backups");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
    }

    public async ValueTask DisposeAsync()
    {
        MainWindowViewModel.SaveDelay = _delay;
        if (_window is not null)
        {
            await _window.InstallSearch;
            await _window.InstallCheck;
        }
        Directory.Delete(_folder, true);
    }

    /// <summary>The window of the list, with two rows, for the tests of every dialog.</summary>
    internal static ProfilesDialog Dialog()
    {
        var settings = new GameSettings { Selected = ["camera"] };
        settings.Profiles.AddRange([Profile.Of(settings, "Maps"), Profile.Of(new GameSettings(), "Bosses")]);
        var profiles = new ProfilesViewModel(PoeGame.PoE1, settings, PatchCatalog.Create, () => { }, _ => { }) { NewName = "New" };
        profiles.SaveCommand.Execute(null); // so that it says something
        return new ProfilesDialog(profiles);
    }

    private const string GameFile = "C:/no/PoE1/Content.ggpk";

    private sealed class Player : IWindowServices, IProfileWindow
    {
        public bool Yes { get; set; } = true;
        public string? File { get; set; }
        public string? Suggested { get; private set; }
        public List<string> Asked { get; } = [];
        public int Closed { get; private set; }
        public ProfilesViewModel? Profiles { get; private set; }
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel)
        {
            Asked.Add(title + "\n" + message);
            return Task.FromResult(Yes);
        }
        public void Open(string pathOrUrl) { }
        public Task<string?> PickProfileAsync() => Task.FromResult(File);
        public Task<string?> PlaceForProfileAsync(string suggestedName)
        {
            Suggested = suggestedName;
            return Task.FromResult(File);
        }
        public void Close() => Closed++;
        public Task ShowProfilesAsync(ProfilesViewModel profiles)
        {
            Profiles = profiles;
            profiles.Window = this;
            return Task.CompletedTask;
        }
    }

    private MainWindowViewModel Start(params string[] on)
    {
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = GameFile;
        settings.For(PoeGame.PoE1).Selected = [.. on];
        settings.Save();
        return Again();
    }

    private MainWindowViewModel Again() =>
        _window = new MainWindowViewModel(checkForUpdate: false, finder: null, checkOodle: () => null) { Window = new Player() };

    private static Player PlayerOf(MainWindowViewModel window) => (Player)window.Window!;

    private static ProfilesViewModel Open(MainWindowViewModel window)
    {
        window.ShowProfilesCommand.Execute(null);
        return PlayerOf(window).Profiles!;
    }

    private static void SaveAs(MainWindowViewModel window, string name)
    {
        var profiles = Open(window);
        profiles.NewName = name;
        profiles.SaveCommand.Execute(null);
    }

    private static void Use(MainWindowViewModel window, string name)
    {
        var profiles = Open(window);
        profiles.UseCommand.Execute(profiles.Rows.Single(r => r.Name == name));
    }

    private static IEnumerable<PatchItemViewModel> Items(MainWindowViewModel window) => window.Groups.SelectMany(g => g.Items);
    private static string On(MainWindowViewModel window) => string.Join(",", Items(window).Where(i => i.IsSelected).Select(i => i.Id).Order(StringComparer.Ordinal));
    private static Camera CameraOf(MainWindowViewModel window) => Items(window).Select(i => i.Patch).OfType<Camera>().Single();
    private static void Switch(MainWindowViewModel window, string id, bool on) => Items(window).Single(i => i.Id == id).IsSelected = on;
    private static string[] Names(MainWindowViewModel window) => [.. Open(window).Rows.Select(r => r.Name)];

    private static ProfileImport Read(string text, PoeGame game = PoeGame.PoE1) => ProfileFile.Read(Encoding.UTF8.GetBytes(text), game, PatchCatalog.Create(game));

    private string Write(string text)
    {
        var path = Path.Combine(_folder, "import.json");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Switching_brings_the_choices_and_options_back_and_leaves_the_game_file() // PF-1, PF-2
    {
        var window = Start("camera", "minimap");
        CameraOf(window).ZoomLevel = 2.7;
        SaveAs(window, "Maps");
        Switch(window, "minimap", false);
        Switch(window, "light", true);
        CameraOf(window).ZoomLevel = 1.8;
        SaveAs(window, "Bosses");
        window.Current = Items(window).Single(i => i.Id == "light");

        Use(window, "Maps");

        Assert.Equal(("camera,minimap", 2.7), (On(window), CameraOf(window).ZoomLevel));
        Assert.Equal((GameFile, "light"), (window.GamePath, window.Current?.Id));
        Assert.Equal((NoticeKind.Success, "Maps is chosen. The game does not change until you click Apply."), (window.Notice!.Kind, (string)window.Notice.Text));
        Assert.Equal(1, PlayerOf(window).Closed);
        Assert.Equal([true, false], Open(window).Rows.Select(r => r.IsInUse));

        Use(window, "Bosses");
        Assert.Equal(("camera,light", 1.8), (On(window), CameraOf(window).ZoomLevel));
        Assert.Equal(["Maps", "Bosses"], Names(window)); // both were saved, so there was nothing to keep
    }

    [Fact]
    public void Profiles_are_there_after_a_restart_and_belong_to_one_game() // PF-1
    {
        var window = Start("camera");
        CameraOf(window).ZoomLevel = 2.7;
        SaveAs(window, "Maps");
        Switch(window, "camera", false);
        window.SaveSettings();

        window = Again();
        Use(window, "Maps");
        Assert.Equal(("camera", 2.7), (On(window), CameraOf(window).ZoomLevel));

        var json = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!["games"]!;
        Assert.Null(json["PoE2"]!["profiles"]);
        Assert.Equal(["name", "selected", "patches"], json["PoE1"]!["profiles"]!.AsArray().Single(p => (string?)p!["name"] == "Maps")!.AsObject().Select(p => p.Key));
    }

    [Fact]
    public void Choices_that_are_in_no_profile_are_kept_until_the_next_ones() // PF-3
    {
        var window = Start("camera");
        SaveAs(window, "Maps");
        Switch(window, "light", true);
        CameraOf(window).ZoomLevel = 3.1;

        Use(window, "Maps");
        Assert.Equal(["Before the switch", "Maps"], Names(window));
        Assert.EndsWith("What you had before is in Profiles, as Before the switch.", window.Notice!.Text);

        Use(window, "Before the switch");
        Assert.Equal(("camera,light", 3.1), (On(window), CameraOf(window).ZoomLevel));
        Use(window, "Maps");
        Assert.Equal(["Before the switch", "Maps"], Names(window)); // still those: nothing new was lost

        Switch(window, "shadow", true);
        Use(window, "Before the switch"); // and the ones that go away now are kept in their place
        Assert.Equal("camera,light", On(window));
        Use(window, "Before the switch");
        Assert.Equal("camera,shadow", On(window));
    }

    [Fact]
    public void The_same_name_replaces_only_after_the_button_says_so()
    {
        var window = Start("camera");
        SaveAs(window, "Maps");
        Switch(window, "light", true);
        var profiles = Open(window);
        Assert.False(profiles.SaveCommand.CanExecute(null));
        profiles.NewName = "Map";
        Assert.Equal("Save", profiles.SaveText);
        profiles.NewName = " maps ";
        Assert.Equal("Replace", profiles.SaveText);
        profiles.SaveCommand.Execute(null);
        Assert.Equal("Maps", profiles.Rows.Single().Name);
        Assert.Equal("2 patches, the same as in the window", profiles.Rows.Single().About);
    }

    [Fact]
    public async Task Delete_asks_and_leaves_the_choices()
    {
        var window = Start("camera");
        SaveAs(window, "Maps");
        var profiles = Open(window);
        PlayerOf(window).Yes = false;
        await profiles.DeleteCommand.ExecuteAsync(profiles.Rows[0]);
        Assert.True(profiles.HasRows);
        PlayerOf(window).Yes = true;
        await profiles.DeleteCommand.ExecuteAsync(profiles.Rows[0]);
        Assert.Equal((false, "camera"), (profiles.HasRows, On(window)));
        Assert.Empty(AppSettings.Load().For(PoeGame.PoE1).Profiles);
    }

    [Fact]
    public async Task An_exported_file_comes_in_as_a_new_profile() // PF-4, PF-5
    {
        var window = Start("camera");
        CameraOf(window).ZoomLevel = 2.7;
        Items(window).Select(i => i.Patch).OfType<UniqueItems>().Single().Selected.Add("Mageblood");
        SaveAs(window, "Bosses: hard?");
        var profiles = Open(window);
        var player = PlayerOf(window);
        player.File = Path.Combine(_folder, "out.json");
        await profiles.ExportCommand.ExecuteAsync(profiles.Rows[0]);
        Assert.Equal(("Bosses_ hard_ PoE1.json", "Bosses: hard? is exported as out.json."), (player.Suggested, profiles.Message));
        var file = File.ReadAllText(player.File);
        Assert.DoesNotContain("no/PoE1", file);
        Assert.DoesNotContain("Mageblood", file); // Unique Items is off, so its list does nothing for the other player

        await profiles.ImportCommand.ExecuteAsync(null);
        Assert.Equal("Add this profile?\nBosses: hard? (2), for PoE 1:\n\u2022 On: Camera\n\u2022 Options that differ from the defaults: 1\n\n"
            + "Nothing changes until you use the profile and click Apply.", player.Asked.Single());
        Assert.Equal(["Bosses: hard?", "Bosses: hard? (2)"], profiles.Rows.Select(r => r.Name));
        Assert.Equal(["Bosses: hard?", "Bosses: hard? (2)"], AppSettings.Load().For(PoeGame.PoE1).Profiles.Select(p => p.Name));
        Assert.Equal("camera", On(window));

        player.Yes = false;
        await profiles.ImportCommand.ExecuteAsync(null);
        Assert.Equal(2, profiles.Rows.Count);
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Every_option_of_every_patch_survives_the_file(PoeGame game) // Accepted when
    {
        var patches = PatchCatalog.Create(game);
        patches.OfType<Camera>().Single().ZoomLevel = 2.7;
        patches.OfType<Minimap>().Single().EdgeColor = new Rgb(9, 8, 7);
        patches.OfType<PostProcess>().Single().Off.Add("vignette");
        patches.OfType<Effects>().Single().Kept.Add("metadata/effects/my_boss");
        patches.OfType<UniqueItems>().Single().Selected.Add("Mageblood");
        patches.OfType<ColorMods>().Single().Groups[0].Color = new Rgb(1, 2, 3);
        var settings = new GameSettings();
        settings.CaptureFrom(patches, patches.Select(p => p.Id));
        Assert.Equal(6, settings.PatchSettings.Count);

        var import = ProfileFile.Read(Encoding.UTF8.GetBytes(ProfileFile.Write(Profile.Of(settings, "All"), "All", game, PatchCatalog.Create(game))), game, PatchCatalog.Create(game));

        Assert.Empty(import.LeftOut);
        Assert.True(import.Profile!.Matches(settings));
    }

    [Fact]
    public async Task What_is_not_known_is_left_out_and_named() // PF-1, PF-5, PF-6, PF-8
    {
        var window = Start("light");
        var player = PlayerOf(window);
        player.File = Write("""
            {"poeRedux":"profile","version":7,"game":"PoE1","name":"Fun\u202E\n name","path":"C:/evil/Content.ggpk","recent":["C:/evil"],"before":false,
             "selected":["camera","black-screen","new-patch",5],"patches":{"camera":{"zoom":"far"},"other":{"a":1},"minimap":{"edgeColor":"no","edgeOpacity":0.5}}}
            """);
        var profiles = Open(window);
        await profiles.ImportCommand.ExecuteAsync(null);

        var asked = player.Asked.Single();
        Assert.Contains("Fun name, for PoE 1:", asked);
        Assert.Contains("Experimental, not for normal play: Black", asked);
        Assert.Contains("Options that differ from the defaults: 1", asked);
        Assert.Contains("Left out, because it is not known here or not valid: ", asked);
        Assert.Contains(" more", asked);
        var left = Read(File.ReadAllText(player.File)).LeftOut;
        Assert.All(["path", "recent", "selected: 5", "unknown patch: new-patch", "unknown patch: other", "camera zoom: \"far\"", "minimap edgeColor: \"no\""], t => Assert.Contains(t, left));

        Use(window, "Fun name");
        Assert.Equal((GameFile, "black-screen,camera"), (window.GamePath, On(window)));
        window.SaveSettings();
        Assert.DoesNotContain("evil", File.ReadAllText(AppSettings.FilePath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"version":1,"game":"PoE1","games":{}}""")] // settings.json
    [InlineData("""{"poeRedux":"profile","game":"PoE1"}""")]
    [InlineData("""{"poeRedux":"profile","game":"PoE1","name":" \n"}""")]
    [InlineData("""{"poeRedux":"profile","game":"1","name":"A"}""")]
    [InlineData("""{"poeRedux":"profile","game":"PoE1","name":"A","name":"B"}""")]
    [InlineData("""{"poeRedux":"profile","game":"PoE1","before":true}""")]
    public async Task Another_file_is_refused_in_plain_words(string text) // PF-7
    {
        var window = Start();
        PlayerOf(window).File = Write(text);
        var profiles = Open(window);
        await profiles.ImportCommand.ExecuteAsync(null);
        Assert.Equal((true, "This file is not a profile of PoeRedux."), (profiles.IsProblem, profiles.Message));
        Assert.Empty(PlayerOf(window).Asked);
        Assert.False(profiles.HasRows);
    }

    [Fact]
    public async Task Files_that_are_too_large_gone_or_of_the_other_game_are_refused() // PF-6, PF-7
    {
        const string good = """{"poeRedux":"profile","game":"PoE2","name":"A"}""";
        var window = Start();
        var player = PlayerOf(window);
        var profiles = Open(window);
        async Task<string> Import(string? path)
        {
            player.File = path;
            await profiles.ImportCommand.ExecuteAsync(null);
            Assert.True(profiles.IsProblem);
            return profiles.Message;
        }
        Assert.Equal("This profile is for PoE 2. Switch to PoE 2 to import it.", await Import(Write(good)));
        Assert.Equal("This file is not a profile of PoeRedux.", await Import(Write(good + new string(' ', ProfileFile.MaxBytes))));
        Assert.Equal("The file cannot be read.", await Import(Path.Combine(_folder, "gone.json")));
        Assert.Empty(player.Asked);

        Assert.Equal(ProfileProblem.None, Read("\uFEFF" + good.PadRight(ProfileFile.MaxBytes - 3), PoeGame.PoE2).Problem); // as large as it may be
        player.File = null; // Cancel in the dialog of Windows
        await profiles.ImportCommand.ExecuteAsync(null);
        Assert.False(profiles.HasRows);
    }

    [Fact]
    public async Task An_export_that_cannot_be_written_says_so()
    {
        var window = Start("camera");
        SaveAs(window, "Maps");
        PlayerOf(window).File = Path.Combine(_folder, "no such folder", "a.json");
        var profiles = Open(window);
        await profiles.ExportCommand.ExecuteAsync(profiles.Rows[0]);
        Assert.Equal((true, "The file cannot be written there. Choose another folder."), (profiles.IsProblem, profiles.Message));
    }

    [Fact]
    public void Without_a_profile_the_settings_are_as_before() // PF-9
    {
        var window = Start("camera");
        Open(window);
        window.SaveSettings();
        Assert.DoesNotContain("profiles", File.ReadAllText(AppSettings.FilePath));

        SaveAs(window, "Maps");
        Switch(window, "light", true);
        window.SaveSettings();
        // Where every version looks for the choices that were used last.
        var game = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!["games"]!["PoE1"]!;
        Assert.Equal(["camera", "light"], game["selected"]!.AsArray().Select(s => (string)s!));
    }

    [Fact]
    public void Damaged_profiles_in_the_settings_cost_only_themselves()
    {
        var window = Start("camera");
        SaveAs(window, "Maps");
        var root = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!;
        var saved = root["games"]!["PoE1"]!["profiles"]!.AsArray();
        foreach (var bad in (string[])["7", "{}", """{"name":3}""", """{"before":true,"selected":["light"]}""", """{"before":true}""", """{"name":"maps","selected":7}"""])
            saved.Add(JsonNode.Parse(bad));
        File.WriteAllText(AppSettings.FilePath, root.ToJsonString());

        window = Again();
        Assert.Equal("camera", On(window));
        Assert.Equal(["Maps", "Before the switch", "maps (2)"], Names(window));
    }

    [Fact]
    public void It_is_off_while_the_app_works_and_during_the_setup() // MN-2
    {
        var window = Start("camera");
        Assert.True(window.ShowProfilesCommand.CanExecute(null));
        window.IsBusy = true;
        Assert.Equal((false, (string)MainWindowViewModel.BusyText), (window.ShowProfilesCommand.CanExecute(null), window.ProfilesTip));
        window.IsBusy = false;
        window.SetupStep = SetupStep.File;
        Assert.False(window.ShowProfilesCommand.CanExecute(null));
    }
}

/// <summary>What a profile from a file does to the game.</summary>
public class ProfileBytesTests
{
    [Fact]
    public void An_apply_with_the_file_gives_the_same_bytes() // Accepted when
    {
        const string character = "metadata/characters/character.ot";
        var files = new Dictionary<string, byte[]> { [character] = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("version 2\r\nPositioned\r\n{\r\n\tteam = 1\r\n}\r\n")] };
        var settings = new GameSettings { Selected = ["camera"] };
        settings.PatchSettings["camera"] = new JsonObject { ["zoom"] = 2.35 };
        var here = Profile.Of(settings, "Maps");
        var there = ProfileFile.Read(Encoding.UTF8.GetBytes(ProfileFile.Write(here, "Maps", PoeGame.PoE1, PatchCatalog.Create(PoeGame.PoE1))),
            PoeGame.PoE1, PatchCatalog.Create(PoeGame.PoE1)).Profile!;

        byte[] Applied(Profile profile)
        {
            var into = new GameSettings();
            profile.PutInto(into);
            var patches = PatchCatalog.Create(PoeGame.PoE1);
            into.ApplyTo(patches);
            using var game = new TestGame(files);
            game.Apply([.. patches.Where(p => profile.Selected.Contains(p.Id))]);
            return game.Read(character)!;
        }
        var bytes = Applied(here);
        Assert.NotEqual(files[character], bytes);
        Assert.Equal(bytes, Applied(there));
    }
}
