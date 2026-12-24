using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>
/// Ready sets of patches. The PR rules are in docs/design/ui-ux-design.md, the QP rules in docs/product/requirements.md.
/// </summary>
public sealed class QuickPresetsTests : IDisposable
{
    private const string A = "metadata/a.ot";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-presets-");
    private readonly (string Settings, string Logs) _before = (AppSettings.FilePath, RunLog.LogDirectory);

    public QuickPresetsTests()
    {
        AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder.FullName, "Logs");
    }

    public void Dispose()
    {
        (AppSettings.FilePath, RunLog.LogDirectory) = _before;
        _folder.Delete(true);
    }

    private static MainWindowViewModel Open(PoeGame game = PoeGame.PoE1, string[]? on = null, string path = "")
    {
        if (on is not null)
        {
            var settings = AppSettings.Load();
            settings.Game = game;
            settings.For(game).Path = path;
            settings.For(game).Selected = [.. on];
            settings.Save();
        }
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
    }

    private static string[] On(MainWindowViewModel window) => [.. window.Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Id).Order(StringComparer.Ordinal)];

    private static string[] Sorted(IEnumerable<string> ids) => [.. ids.Order(StringComparer.Ordinal)];

    private static (bool, bool, bool) Marked(MainWindowViewModel w) => (w.IsBalanced, w.IsInfoOnly, w.IsCustom);

    private static PatchItemViewModel Item(MainWindowViewModel window, string id) => window.Groups.SelectMany(g => g.Items).Single(i => i.Id == id);

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Own_patches_and_options_come_back(PoeGame game) // PR-1 to PR-4, QP-2
    {
        string[] own = ["camera", "color-mods", "light"];
        var window = Open(game, own);
        ((CameraViewModel)Item(window, "camera").Settings).Zoom = 3.1;
        window.SaveSettings();
        var options = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!["games"]![game.ToString()]!["patches"]!.ToJsonString();
        Assert.Equal((false, false, true), Marked(window));

        window.IsBalanced = true;
        Assert.Equal(Sorted(MainWindowViewModel.Balanced), On(window));
        Assert.Equal((true, false, false), Marked(window));
        window.IsInfoOnly = true;
        Assert.Equal(Sorted(MainWindowViewModel.InfoOnly), On(window));
        Assert.Equal((false, true, false), Marked(window));
        window.IsCustom = true;

        Assert.Equal(Sorted(own), On(window));
        Assert.Equal((false, false, true), Marked(window));
        window.SaveSettings();
        Assert.Equal(options, JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!["games"]![game.ToString()]!["patches"]!.ToJsonString());
    }

    [Fact]
    public void Own_patches_are_kept_for_each_game_after_a_restart() // QP-1, QP-6
    {
        var window = Open(PoeGame.PoE1, ["light", "camera"]);
        window.IsBalanced = true;
        window.SaveSettings();
        // An older version reads this list only.
        var saved = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!["games"]!["PoE1"]!;
        Assert.Equal(Sorted(MainWindowViewModel.Balanced), saved["selected"]!.AsArray().Select(n => (string)n!));

        window = Open();
        Assert.Equal((true, true), (window.IsBalanced, window.CanUseCustom));
        window.IsPoe2 = true;
        Assert.False(window.CanUseCustom);
        window.IsPoe1 = true;
        window.IsCustom = true;
        Assert.Equal(["camera", "light"], On(window));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("[1, null]")]
    [InlineData("[\"no-such-patch\"]")]
    public void A_saved_choice_that_is_not_valid_costs_nothing(string own)
    {
        File.WriteAllText(AppSettings.FilePath, $$"""{ "version": 1, "game": "PoE1", "games": { "PoE1": { "path": "", "selected": ["camera"], "own": {{own}} } } }""");
        var window = Open();
        Assert.Equal(["camera"], On(window));
        window.IsBalanced = true;
        window.IsCustom = true;
        Assert.Equal(["camera"], On(window));
    }

    [Fact]
    public void A_new_player_has_no_preset_and_nothing_to_bring_back() // PR-3, PR-5
    {
        var window = Open();
        Assert.Empty(On(window));
        Assert.Equal((false, false, false), Marked(window));
        Assert.False(window.CanUseCustom);

        window.IsBalanced = true;
        Assert.False(window.CanUseCustom);
        window.IsCustom = true;
        Assert.True(window.IsBalanced);
    }

    [Fact]
    public void One_patch_off_by_hand_marks_Custom() // PR-4
    {
        var window = Open();
        window.IsBalanced = true;
        var told = new HashSet<string?>();
        window.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        Item(window, "shadow").IsSelected = false;

        Assert.Equal((false, false, true), Marked(window));
        Assert.Superset(new HashSet<string?> { nameof(window.IsBalanced), nameof(window.IsCustom), nameof(window.CanUseCustom) }, told);
        Assert.NotEqual(StatusOffer.Undo, window.Offer); // it would take back the click on the patch too
    }

    [Fact]
    public void The_sets_on_the_way_are_never_shown() // a radio button that shows Custom would choose it
    {
        var window = Open(on: ["light", "corpse"]);
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(window.IsCustom) && window.IsCustom)
                window.IsCustom = true;
            if (e.PropertyName is nameof(window.IsBalanced) or nameof(window.IsCustom))
                Assert.Equal((true, false, false), Marked(window));
        };
        window.IsBalanced = true;
        Assert.True(window.IsBalanced);
    }

    [Fact]
    public async Task Undo_brings_back_what_was_on_and_what_was_said() // PR-2
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        var window = Open(on: ["light"], path: game.IndexPath);
        await window.InstallCheck;
        var said = window.Notice = new Notice(NoticeKind.Success, Phrase.Raw("Applied."));

        window.IsBalanced = true;
        Assert.Equal((StatusOffer.Undo, "Balanced turned on. Click Apply to put it into the game."), (window.Offer, window.StatusText));
        window.IsInfoOnly = true;
        Assert.StartsWith("Info Only turned on.", window.StatusText);

        window.UndoPresetCommand.Execute(null);
        Assert.True(window.IsBalanced);
        Assert.Equal(said, window.Notice);
        window.IsCustom = true;
        Assert.Equal(["light"], On(window));
        window.UndoPresetCommand.Execute(null);
        Assert.True(window.IsBalanced);
    }

    [Fact]
    public void Undo_of_the_first_preset_forgets_its_choice_too() // PR-3
    {
        var window = Open();
        window.IsBalanced = true;
        window.UndoPresetCommand.Execute(null);
        Assert.Empty(On(window));
        Assert.Equal((false, null), (window.CanUseCustom, window.Notice));
    }

    [Fact]
    public async Task What_needs_the_player_stays() // ST-5
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(TextPatch.Append("1", A));
        game.Install(new Dictionary<string, byte[]> { [A] = Text("a") });
        var window = Open(on: ["light"], path: game.IndexPath);
        await window.InstallCheck;
        Assert.Equal(StatusOffer.Replaced, window.Offer);

        window.IsBalanced = true;

        Assert.True(window.IsBalanced);
        Assert.Equal(StatusOffer.Replaced, window.Offer);
    }

    [Fact]
    public async Task During_a_run_or_a_search_the_presets_do_nothing() // QP-5
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(TextPatch.Append("1", A));
        var window = Open(on: ["light", "camera"], path: game.IndexPath);
        await window.InstallCheck;

        window.IsBusy = true;
        window.IsBalanced = true;
        window.IsBusy = false;
        Assert.Equal(["camera", "light"], On(window));

        window.StartSearchCommand.Execute(null);
        Assert.True(window.IsSearching);
        window.IsBalanced = true;
        Assert.Equal(["camera", "light"], On(window));
    }

    [Fact]
    public async Task A_preset_does_not_block_the_open_question_about_an_error()
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(TextPatch.Append("1", A));
        var window = Open(on: ["light", "camera"], path: game.IndexPath);
        await window.InstallCheck;
        window.AskForErrorCommand.Execute(null);

        window.IsBalanced = true;

        Assert.Equal((StatusOffer.Undo, true), (window.Offer, window.OffersSearch));
        window.StartSearchCommand.Execute(null);
        Assert.True(window.IsSearching);
    }

    [Fact]
    public void A_preset_is_a_change_like_any_other() // QP-5
    {
        var window = Open(on: ["light"]);
        window.IsBalanced = true;
        Assert.True(window.SavePending);
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void The_presets_hold_only_known_safe_patches(PoeGame game) // PR-6, PR-7
    {
        var patches = PatchCatalog.Create(game).ToDictionary(p => p.Id);
        Assert.All(MainWindowViewModel.Balanced.Concat(MainWindowViewModel.InfoOnly), id => Assert.False(patches[id].Experimental));
        Assert.Empty(MainWindowViewModel.Balanced.Intersect(["particles", "effects", "corpse"]));
    }

    [Fact]
    public void A_preset_says_what_it_shows_and_hides() // PB-1
    {
        var window = Open();
        Assert.Equal(new("Shows: camera, map, mod colors, icons", "Hides: shadows, Delirium fog", false), window.BalancedCard);
        Assert.Equal(new("Shows: camera, map, mod colors, icons", "Hides: nothing", false), window.InfoOnlyCard);
        window.IsVietnamese = true;
        try
        {
            Assert.Equal(new("Hiện: camera, bản đồ, màu mod, biểu tượng", "Ẩn: đổ bóng, sương Delirium", false), window.BalancedCard);
            Assert.Equal("Ẩn: không có gì", window.InfoOnlyCard.Second);
        }
        finally { window.IsEnglish = true; }
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Every_patch_has_its_word(PoeGame game) // PB-2: one added to a preset is named without another change
    {
        Assert.All(PatchCatalog.Create(game), p => Assert.NotNull(PresetCard.Word(p.Id)));
        Assert.Equal("Hides: shadows, Delirium fog, weather", PresetCard.OfPreset([.. MainWindowViewModel.Balanced, "environment"]).Second);
    }

    [Fact]
    public void Custom_counts_the_choice_it_would_bring_back() // PB-3
    {
        var window = Open();
        Assert.Equal(new("Your own choice", "", false), window.CustomCard);
        window.IsBalanced = true;
        Assert.Equal("Your own choice", window.CustomCard.First);

        window = Open(on: ["camera", "light", "mtx"]);
        Assert.Equal(new("3 patches on, 2 hide something", "", false), window.CustomCard);
        window.IsInfoOnly = true;
        Assert.Equal(new("3 patches on, 2 hide something", "", false), window.CustomCard);

        var told = new HashSet<string?>();
        window.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Item(window, "camera").IsSelected = false;
        Assert.Equal(new("3 patches on, none hides anything", "", false), window.CustomCard);
        Assert.Contains(nameof(window.CustomCard), told);
    }

    [Theory]
    [InlineData("camera", "1 patch on, it hides nothing")]
    [InlineData("light", "1 patch on, it hides something")]
    [InlineData("camera light", "2 patches on, 1 hides something")]
    public void The_count_reads_well_for_one(string ids, string text) =>
        Assert.Equal(new(text, "", false), PresetCard.OfOwn(ids.Split(' ')));

    [Theory]
    [InlineData("particles")]
    [InlineData("effects")]
    [InlineData("corpse")]
    public void Patches_that_may_hide_dangers_are_named_on_the_card(string id) // PB-4
    {
        Assert.Equal(new("1 patch on, it hides something", "May hide dangers", true), PresetCard.OfOwn([id]));
        Assert.True(PresetCard.OfPreset(["camera", id]).MayHideDangers);
        Assert.EndsWith(", maybe dangers", PresetCard.OfPreset(["camera", id]).Second);
    }

    [Fact]
    public void A_patch_that_the_game_does_not_have_is_left_out() // QP-3
    {
        AppSettings.Load();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null,
            catalog: g => [.. PatchCatalog.Create(g).Where(p => p.Id != "delirium")]);
        window.IsBalanced = true;
        Assert.True(window.IsBalanced);
        Assert.Equal(5, On(window).Length);
        Assert.DoesNotContain("Delirium", window.BalancedTip);
        Assert.Equal("Hides: shadows", window.BalancedCard.Second);
    }
}
