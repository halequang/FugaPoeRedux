using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using Xunit;
using static PoeRedux.Tests.MissingUniquesTests;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>Parts of a patch that find nothing while the others work. The PR rules are in docs/product/requirements.md.</summary>
public sealed class PartialResultTests
{
    private const string Env = "metadata/environmentsettings/", Rain = "{\r\n  \"rain_intensity\": 0.5\r\n}", Fog = "{\r\n  \"fog\": {}\r\n}";
    private const string Reveal = "res_color = float4(1.0f, 0.0f, 0.0f, 1.0f);\r\n";
    private const string Floor = "float4 walkable_color = float4(0, 0, 0, 0);\r\n";
    private const string Edges = "float4 walkability_map_color = lerp(walkable_color, float4(1, 1, 1, 1), walkable_to_edge_ratio);\r\n";
    private const string Boundary = "walkability_map_color = lerp(walkability_map_color * float4(1, 1, 1, visibility), float4(0, 0, 1, 1), pow(saturate(unexplored_edge), 2));\r\n";
    private const string Found = "Found nothing in the last Apply.";

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    private static TestGame Game(params (string Path, byte[] Bytes)[] files) => new(files.ToDictionary(f => f.Path, f => f.Bytes));

    private static Notice Apply(TestGame game, params IPatch[] patches)
    {
        var result = game.Apply(patches);
        PartReport.Show(patches, result);
        return MainWindowViewModel.AppliedNotice(patches, result);
    }

    [Fact]
    public void The_result_names_the_switches_that_found_nothing() // PR-1, PR-2
    {
        using var game = Game((Env + "x.env", Utf16(Rain)));

        var notice = Apply(game, new EnvironmentLayers());

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Equal("Applied 1 patch, 1 file changed. Environment: Fog, Screen fog, Area layer, Ambient effects, Post-processing layer and Clouds found nothing", notice.Text);
    }

    [Fact]
    public void Switches_may_find_their_text_in_different_files_and_in_a_patched_game() // PR-1
    {
        using var game = Game((Env + "a.env", Utf16(Rain)), (Env + "b.env", Utf16(Fog)));
        EnvironmentLayers Two()
        {
            var patch = new EnvironmentLayers();
            patch.Off.UnionWith(patch.Switches.Select(s => s.Id).Except(["fog", "rain_intensity"]));
            return patch;
        }

        Assert.DoesNotContain("found nothing", Apply(game, Two()).Text);
        Assert.DoesNotContain("found nothing", Apply(game, Two()).Text); // looks at the originals, not at its own work
    }

    [Fact]
    public void A_switch_that_is_off_is_not_reported() // PR-5
    {
        using var game = Game((Env + "x.env", Utf16(Rain)));
        var patch = new EnvironmentLayers();
        patch.Off.UnionWith(patch.Switches.Select(s => s.Id).Except(["rain_intensity", "fog"]));
        var panel = new SwitchesViewModel(patch);

        Assert.EndsWith(". Environment: Fog found nothing", Apply(game, patch).Text);

        var fog = panel.Switches.Single(s => s.Id == "fog");
        Assert.Equal(Found, fog.Note);
        Assert.All(panel.Switches.Where(s => s != fog), s => Assert.Null(s.Note));
        fog.IsOn = false;
        Assert.Null(fog.Note);
    }

    [Fact]
    public void A_patch_that_found_nothing_at_all_is_named_once() // PR-2
    {
        using var game = Game((Env + "x.env", Utf16("{}")));

        Assert.Equal("Applied 0 of 1 patch, 0 files changed. Nothing found for Environment: wrong game or outdated PoE Redux", Apply(game, new EnvironmentLayers()).Text);
    }

    [Fact]
    public void Screen_filters_and_light_report_too() // PR-1
    {
        using var game = Game(("shaders/postprocessuber.hlsl", Text("if( vignette_enable ) if( desaturation_enable )")),
            (Env + "x.env", Utf16("{ \"player_light\": 1, \"environment_mapping\": 1, \"directional_light\": 1 }")));

        Assert.EndsWith(". Screen Filters: Background blur found nothing. Light: Bounced light found nothing", Apply(game, new PostProcess(), new Light()).Text);
    }

    [Theory]
    [InlineData(Reveal, Boundary + Floor + Edges, "")]
    [InlineData("changed", Boundary + Floor + Edges, ". Minimap: Whole minimap found nothing")]
    [InlineData(Reveal, Floor + Edges, ". Minimap: Boundary and tint found nothing")]
    [InlineData(Reveal, Boundary + Edges, ". Minimap: Boundary and tint, Floor and Edges found nothing")] // it then writes no color
    public void The_minimap_reports_its_parts(string visibility, string blending, string expected) // PR-1, PR-3
    {
        using var game = Game(("shaders/minimap_visibility_pixel.hlsl", Text(visibility)), ("shaders/minimap_blending_pixel.hlsl", Text(blending)));
        var patch = new Minimap();
        var panel = new MinimapViewModel(patch);

        var text = Apply(game, patch).Text.English;

        Assert.Equal(expected, text.Contains(". ") ? text[text.IndexOf(". ", StringComparison.Ordinal)..] : "");
        Assert.Equal(expected.Contains("Whole") ? "Whole minimap: found nothing in the last Apply." : null, panel.RevealNote);
        Assert.Equal(expected.Contains("Boundary") ? Found : null, panel.BoundaryNote);
        Assert.Equal(expected.Contains("Floor") ? Found : null, panel.FloorNote);
        Assert.Equal(expected.Contains("Edges") ? Found : null, panel.EdgesNote);
    }

    [Fact]
    public void Monster_icons_report_switches_and_a_replaced_icon() // PR-1, PR-4
    {
        // Monsters by rarity work; there is no file for bosses or a breach.
        using var game = Game(
            ("metadata/monsters/monster.ot", Utf16("version 2\r\n")), ("metadata/characters/character.ot", Utf16("version 2\r\n")),
            ("data/stats.datc64", Table(8, [new Row().String(0, "monster_minimap_icon")])),
            ("data/minimapicons.datc64", Table(8, new MonsterIcons(PoeGame.PoE1) is var all
                ? all.Switches.Select(s => all.IconOf(s.Id)!).Distinct().Select(i => new Row().String(0, i)) : [])));
        var patch = new MonsterIcons(PoeGame.PoE1);
        patch.Off.UnionWith(patch.Switches.Select(s => s.Id).Except(["normal", "rare", "bosses", "breach"]));
        patch.SetIcon("rare", "GoneIcon");
        var panel = new MonsterIconsViewModel(patch, new IconCatalog(PoeGame.PoE1));

        var notice = Apply(game, patch);

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Contains(". Monster Icons: Bosses and ", notice.Text);
        string? Note(string id) => panel.Switches.Single(s => s.Id == id).Note;
        Assert.Equal((null, Found, Found), (Note("normal"), Note("bosses"), Note("breach")));
        Assert.Equal("The icon you chose is no longer in the game. The default one is used.", Note("rare"));
    }

    [Fact]
    public async Task The_window_shows_the_notes_until_the_next_run() // PR-3
    {
        using var game = Game((Env + "x.env", Utf16(Rain)));
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["environment"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.InstallCheck;
        var fog = ((SwitchesViewModel)window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "environment").Settings).Switches.Single(s => s.Id == "fog");
        var told = 0;
        fog.PropertyChanged += (_, e) => told += e.PropertyName == nameof(fog.Note) ? 1 : 0;

        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(Found, fog.Note);
        Assert.True(told > 0);
        Assert.Contains("environment: found nothing: Fog, ", string.Concat(Directory.GetFiles(RunLog.LogDirectory).Select(File.ReadAllText)));

        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Null(fog.Note);
    }
}
