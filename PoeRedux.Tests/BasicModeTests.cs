using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>
/// Basic and Advanced. The MO, AD and FD rules are in docs/design/ui-ux-design.md, the BM rules in docs/product/requirements.md.
/// </summary>
public sealed class BasicModeTests : IDisposable
{
    private const string A = "metadata/a.ot";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-basic-");
    private readonly (string Settings, string Logs) _before = (AppSettings.FilePath, RunLog.LogDirectory);

    public BasicModeTests()
    {
        AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder.FullName, "Logs");
    }

    public void Dispose()
    {
        (Phrase.Language, Phrase.SystemLanguage) = (Language.English, Language.English);
        (AppSettings.FilePath, RunLog.LogDirectory) = _before;
        _folder.Delete(true);
    }

    private static MainWindowViewModel Open(params string[] on) => Open(PoeGame.PoE1, on);

    private static MainWindowViewModel Open(PoeGame game, string[] on)
    {
        var settings = AppSettings.Load();
        settings.Mode = UiMode.Basic;
        settings.Game = game;
        settings.For(game).Selected = [.. on];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        window.LookAroundCommand.Execute(null); // without a file the setup hides the cards and Undo
        return window;
    }

    private static PatchItemViewModel Item(MainWindowViewModel window, string id) => window.Groups.SelectMany(g => g.Items).Single(i => i.Id == id);

    private static string[] On(MainWindowViewModel window) =>
        [.. window.Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Id).Order(StringComparer.Ordinal)];

    private static (bool, bool, bool) Level(MainWindowViewModel w) => (w.IsShowAll, w.IsClearer, w.IsLevelCustom);

    private static string[] Others(MainWindowViewModel w) => [.. w.OthersOn.Select(o => o.Text)];

    [Fact]
    public void Another_mode_changes_only_the_mode() // MO-1, BM-2
    {
        var window = Open("camera", "particles", "black-screen");
        ((CameraViewModel)Item(window, "camera").Settings).Zoom = 4.5;
        window.SaveSettings();
        var before = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!.AsObject();

        window.IsAdvanced = true;
        Assert.Equal((false, true, true), (window.IsBasic, window.IsAdvanced, window.SavePending));
        window.SavePendingNow();
        var after = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!.AsObject();

        Assert.Equal(("basic", "advanced"), ((string?)before["uiMode"], (string?)after["uiMode"]));
        before.Remove("uiMode");
        after.Remove("uiMode");
        Assert.Equal(before.ToJsonString(), after.ToJsonString());

        window.IsBasic = true;
        window.SavePendingNow();
        Assert.Equal(UiMode.Basic, AppSettings.Load().Mode);
    }

    [Fact]
    public void Each_control_of_Basic_is_the_row_of_Advanced() // BM-2
    {
        var window = Open();
        foreach (var (row, id) in new[] { (window.CameraRow, "camera"), (window.MinimapRow, "minimap"), (window.IconsRow, "monster-icons"),
            (window.LifeBarsRow, "monster-hp"), (window.ColorsRow, "color-mods") })
            Assert.Same(Item(window, id), row);

        var told = new HashSet<string?>();
        window.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        window.IsPoe2 = true;
        Assert.Same(Item(window, "camera"), window.CameraRow);
        Assert.Contains(nameof(window.CameraRow), told);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("\"expert\"", false)]
    [InlineData("7", false)]
    [InlineData("\"basic\"", true)]
    [InlineData("\"advanced\"", false)]
    public void Settings_without_a_known_mode_open_in_Advanced(string? mode, bool basic) // MO-9
    {
        File.WriteAllText(AppSettings.FilePath, $$"""
            { "version": 1, "game": "PoE1", {{(mode is null ? "" : $"\"uiMode\": {mode},")}} "games": { "PoE1": { "path": "", "selected": ["camera", "light"] } } }
            """);

        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);

        Assert.Equal((basic, !basic), (window.IsBasic, window.IsAdvanced));
        Assert.Equal(["camera", "light"], On(window));
    }

    [Fact]
    public void A_new_player_starts_in_Basic_and_stays_there() // MO-9
    {
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        Assert.True(window.IsBasic);
        window.CameraRow!.IsSelected = true;
        window.SavePendingNow();

        Assert.True(new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null).IsBasic);
    }

    [Fact]
    public void Unreadable_settings_open_in_Advanced() // MO-9: the file exists
    {
        File.WriteAllText(AppSettings.FilePath, "{ broken");
        Assert.True(new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null).IsAdvanced);
    }

    [Fact]
    public void Patches_without_a_switch_are_named_and_lead_to_Advanced() // MO-2, BM-1
    {
        var window = Open("camera", "unique-items", "shadow");
        Assert.Equal(["Unique Items", "Shadows"], Others(window)); // Shadows alone is no level
        Assert.False(window.OthersWarn);

        Item(window, "delirium").IsSelected = true;
        Assert.Equal(["Unique Items"], Others(window));
        Item(window, "black-screen").IsSelected = true;
        Assert.Equal(["Unique Items", "Black Screen (Experimental)"], Others(window));
        Assert.True(window.OthersWarn);
        window.IsVietnamese = true;
        Assert.Equal(["Đồ unique", "Màn hình đen (Thử nghiệm)"], Others(window));

        window.OthersOn[1].OpenCommand.Execute(null);

        Assert.Equal((true, "black-screen"), (window.IsAdvanced, window.Current!.Id));
        Item(window, "black-screen").IsSelected = false;
        Item(window, "unique-items").IsSelected = false;
        Assert.False(window.HasOthers);
    }

    [Theory]
    [InlineData(PoeGame.PoE1, 17)]
    [InlineData(PoeGame.PoE2, 18)]
    public void The_level_follows_from_the_ten_patches_that_hide_something(PoeGame game, int count) // MO-3, BM-4, AD-1
    {
        Assert.Equal(10, MainWindowViewModel.Hiding.Count);
        var window = Open(game, []);
        Assert.Equal($"Advanced: all {count} patches", window.AllPatchesText);
        Assert.All(MainWindowViewModel.Hiding, id => Item(window, id));
        Assert.Equal((true, false, false), Level(window));

        window.IsClearer = true;
        Assert.Equal(["delirium", "shadow"], On(window));
        Assert.Equal((false, true, false), Level(window));

        foreach (var id in MainWindowViewModel.Hiding.Except(MainWindowViewModel.Clearer))
        {
            Item(window, id).IsSelected = true;
            Assert.Equal((false, false, true), Level(window));
            Item(window, id).IsSelected = false;
        }
        Item(window, "black-screen").IsSelected = true;
        Assert.Equal((false, true, false), Level(window));

        window.IsLevelCustom = true; // it only shows
        Assert.Equal(["black-screen", "delirium", "shadow"], On(window));
    }

    [Fact]
    public void Show_all_says_what_else_it_turned_off_and_can_be_undone() // BM-3
    {
        var window = Open("camera", "shadow", "particles", "effects");
        window.IsShowAll = true;

        Assert.Equal(["camera"], On(window));
        Assert.Equal("Show all: 2 more patches from Advanced were turned off.", window.StatusText);
        Assert.Equal(StatusOffer.Undo, window.Offer);
        window.IsVietnamese = true;
        Assert.Equal("Hiện hết: đã tắt thêm 2 mục trong Nâng cao.", window.StatusText);

        window.UndoPresetCommand.Execute(null);
        Assert.Equal(["camera", "effects", "particles", "shadow"], On(window));
        Assert.Equal((false, false, true), Level(window));
        Assert.NotEqual(StatusOffer.Undo, window.Offer);
    }

    [Fact]
    public void Levels_that_lose_nothing_from_Advanced_say_nothing() // BM-3
    {
        var window = Open("shadow", "delirium");
        window.IsShowAll = true;
        Assert.Equal((null, false), (window.Notice, (window.Offer == StatusOffer.Undo)));

        Item(window, "corpse").IsSelected = true;
        window.IsClearer = true;
        Assert.Equal("Clearer: 1 more patch from Advanced was turned off.", window.StatusText);
        window.CameraRow!.IsSelected = true; // a change by hand ends the Undo
        Assert.False((window.Offer == StatusOffer.Undo));
    }

    [Fact]
    public void A_level_after_a_preset_ends_its_undo() // BM-3, PR-7
    {
        var window = Open("camera");
        window.IsBalanced = true;
        Assert.True((window.Offer == StatusOffer.Undo));

        window.IsShowAll = true;

        Assert.False((window.Offer == StatusOffer.Undo));
        Assert.DoesNotContain("shadow", On(window));
    }

    [Fact]
    public void A_higher_zoom_draws_the_ground_smaller() // ZP-1
    {
        double[] scales = [.. CameraViewModel.QuickZooms.Append(MainWindowViewModel.HighestSliderZoom).Select(PoeRedux.Views.ZoomSketch.ScaleAt)];
        Assert.Equal(scales.OrderDescending(), scales);
        Assert.Equal(scales.Length, scales.Distinct().Count());
        Assert.InRange(PoeRedux.Views.ZoomSketch.ScaleAt(Patches.Camera.MaxZoom), 0.1, scales[^1]); // still a drawing
    }

    [Fact]
    public void A_zoom_from_Advanced_stays_when_Basic_opens_and_closes() // ZP-4
    {
        var window = Open(on: ["camera"]);
        ((CameraViewModel)Item(window, "camera").Settings).Zoom = 5;
        window.IsBasic = true;
        window.SliderZoom = window.SliderZoom; // what the slider gives back
        window.IsAdvanced = true;
        window.SaveSettings();
        Assert.Equal(5.0, ((CameraViewModel)Item(Open(), "camera").Settings).Zoom);
    }

    [Fact]
    public void Moving_the_slider_is_saved_once_at_the_end() // ZP-3, ZP-6
    {
        var window = Open(on: ["light"]);
        var before = File.ReadAllText(AppSettings.FilePath);
        foreach (var zoom in new[] { 2.3, 2.2, 2.1, 2.0 })
            window.SliderZoom = zoom;
        Assert.Equal((true, before), (window.SavePending, File.ReadAllText(AppSettings.FilePath)));

        window.SavePendingNow();

        var saved = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!["games"]!["PoE1"]!;
        Assert.Equal(["camera", "light"], saved["selected"]!.AsArray().Select(n => (string)n!).Order(StringComparer.Ordinal));
        Assert.Equal(2.0, (double)saved["patches"]!["camera"]!["zoom"]!);
        Assert.Equal((1.2, 3.0), (MainWindowViewModel.LowestSliderZoom, MainWindowViewModel.HighestSliderZoom));
    }

    [Fact]
    public void The_zoom_is_that_of_Camera_and_a_higher_one_stays() // MO-5, ZP-4, ZP-6
    {
        var window = Open();
        var camera = (CameraViewModel)Item(window, "camera").Settings;
        Assert.Equal((2.4, "2.4"), (window.SliderZoom, window.ZoomText));

        camera.Zoom = 6.5;
        Assert.Equal((3.0, "6.5", 6.5), (window.SliderZoom, window.ZoomText, window.ShownZoom));
        window.SliderZoom = 3; // what a slider at its end gives back
        Assert.Equal((6.5, false), (camera.Zoom, window.CameraRow!.IsSelected));
        Assert.DoesNotContain(window.Zooms, z => z.IsCurrent);

        window.SliderZoom = 2.0999999;
        Assert.Equal((2.1, true, "2.1"), (camera.Zoom, window.CameraRow.IsSelected, window.ZoomText));
        Assert.Equal("2.1", window.Zooms.Single(z => z.IsCurrent).Text);
        window.Zooms[0].PickCommand.Execute(null);
        Assert.Equal((1.2, 1.2), (camera.Zoom, window.SliderZoom));
    }

    [Fact]
    public void The_example_lines_have_the_colors_of_the_player() // MO-6
    {
        var window = Open("color-mods");
        var colors = (ColorModsViewModel)Item(window, "color-mods").Settings;
        colors.Groups.Single(g => g.Id == "Dangerous").Color = Avalonia.Media.Color.Parse("#123456");

        Assert.Equal(Avalonia.Media.Color.Parse("#123456"), window.DangerousGroup!.Color);
        Assert.Equal("Good", window.GoodGroup!.Id);
        Assert.EndsWith("(Dangerous)", window.DangerousLine);
        window.IsVietnamese = true;
        Assert.StartsWith("25% increased Monster Attack Speed", window.DangerousLine);
        Assert.DoesNotContain("Dangerous", window.DangerousLine);
    }

    [Fact]
    public void What_needs_an_answer_in_Advanced_is_named_with_a_link() // BM-6
    {
        var window = Open("effects");
        Assert.False(window.HasNeedAdvanced);

        var effects = (Effects)Item(window, "effects").Patch;
        effects.Memory.Load(new JsonObject { ["gone"] = new JsonArray(effects.Kept.First()) });
        Item(window, "effects").Settings.ShowGone();
        window.IsBusy = true; // as after an Apply, which finds them
        window.IsBusy = false;

        var link = Assert.Single(window.NeedAdvanced);
        Assert.Equal("Effects: 1 kept folder is no longer in the game", link.Text);
        link.OpenCommand.Execute(null);
        Assert.Equal((true, "effects"), (window.IsAdvanced, window.Current!.Id));
    }

    [Fact]
    public void Patches_that_can_hide_dangers_are_marked() // AD-3
    {
        var window = Open();
        Assert.Equal(["corpse", "effects", "particles"],
            window.Groups.SelectMany(g => g.Items).Where(i => i.MayHideDangers).Select(i => i.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task What_is_not_in_the_game_yet_and_the_backup_line_follow_an_apply() // MO-8, MO-10
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        var settings = AppSettings.Load();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false,
            catalog: _ => [new TextPatch("camera", text => text + "1", A), new Shadow(), new Delirium(), new AtlasFog()]);
        await window.InstallCheck;
        Assert.False(window.HasUsableBackup);

        await window.ApplyCommand.ExecuteAsync(null);
        await window.InstallCheck;
        Assert.Equal((true, false, false), (window.HasUsableBackup, window.CameraRow!.Waits, window.LevelWaits));

        window.IsClearer = true;
        Item(window, "atlas-fog").IsSelected = true;
        Assert.True(window.LevelWaits);
        Assert.Equal(["Atlas Fog · not applied yet"], Others(window));

        // While a run works, nothing can be chosen, but the mode can.
        window.IsBusy = true;
        window.IsShowAll = true;
        window.IsAdvanced = false;
        window.IsAdvanced = true;
        Assert.Equal((true, true), (window.IsClearer, window.IsAdvanced));
        window.IsBusy = false;
    }

    [Fact]
    public async Task A_search_locks_Basic_and_names_a_patch_it_has_no_switch_for() // FD-1 to FD-3
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        var settings = AppSettings.Load();
        settings.Mode = UiMode.Basic;
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["atlas-fog"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, catalog: _ => [new TextPatch("atlas-fog", text => text + "1", A), new Camera(), new Shadow(), new Delirium()]);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        await window.InstallCheck;

        window.StartSearchCommand.Execute(null);
        Assert.True(window.IsSearching);
        window.SliderZoom = 1.5;
        window.IsClearer = true;
        Assert.Equal((2.4, true), (window.SliderZoom, window.IsShowAll));

        for (var round = 0; round < 6 && !window.SearchFound; round++)
        {
            if (window.SearchApplyText is not null)
                await window.SearchApplyCommand.ExecuteAsync(null);
            if (window.Search!.Testing.Contains("atlas-fog") || window.Search.Step == SearchStep.Again)
                await window.ProblemThereCommand.ExecuteAsync(null);
            else
                await window.ProblemGoneCommand.ExecuteAsync(null);
        }
        Assert.True(window.SearchFound);
        Assert.Contains("atlas-fog", window.SearchText, StringComparison.OrdinalIgnoreCase);
        window.LeaveOffCommand.Execute(null);
        Assert.DoesNotContain("atlas-fog", On(window));
        Assert.Equal((true, false), (window.IsBasic, window.HasOthers));
    }
}
