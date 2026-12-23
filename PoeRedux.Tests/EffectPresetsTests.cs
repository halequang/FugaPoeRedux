using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.ViewModels;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Clean, Safe and Custom in Effects and Particles. The EP rules are in docs/product/requirements.md.</summary>
public class EffectPresetsTests
{
    private const string Cast = "metadata/effects/spells/monsters_effects/test_rune/x";
    private const string Modifier = "metadata/monsters/monstermods/test_volatile/x";
    private const string Particle = "metadata/particles/monster_effects/test_circle/x";
    private const string Skill = "metadata/effects/spells/test_skill/x";
    private static readonly string[] Types = [".epk", ".ao", ".pet", ".trl"];

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    private static Dictionary<string, byte[]> Files() => new[] { Cast, Modifier, Particle, Skill }
        .SelectMany(f => Types.Select(t => f + t))
        .Where(p => !p.StartsWith("metadata/particles/", StringComparison.Ordinal) || p.EndsWith(".pet", StringComparison.Ordinal) || p.EndsWith(".trl", StringComparison.Ordinal))
        .ToDictionary(p => p, p => Utf16(p.EndsWith(".ao", StringComparison.Ordinal) ? "client\r\n{\r\n\tParticleEffects\r\n\t{\r\n\t\ta = 1\r\n\t}\r\n}\r\n" : "1 " + p));

    private static FolderSweepPatch Patch(string id, PoeGame game) => PatchCatalog.Create(game).OfType<FolderSweepPatch>().Single(p => p.Id == id);

    private static (FoldersViewModel Effects, FoldersViewModel Particles) Pair(PoeGame game = PoeGame.PoE2)
    {
        var effects = new FoldersViewModel(Patch("effects", game)) { IsOn = true };
        var particles = new FoldersViewModel(Patch("particles", game)) { IsOn = true };
        FoldersViewModel.Pair([effects, particles]);
        return (effects, particles);
    }

    private static void Add(FoldersViewModel panel, string folder)
    {
        panel.AddToBoth = false;
        panel.NewFolder = folder;
        Assert.True(panel.AddCommand.CanExecute(null));
        panel.AddCommand.Execute(null);
    }

    public static TheoryData<string, PoeGame> Both => new()
    {
        { "effects", PoeGame.PoE1 }, { "effects", PoeGame.PoE2 }, { "particles", PoeGame.PoE1 }, { "particles", PoeGame.PoE2 },
    };

    [Theory, MemberData(nameof(Both))]
    public void Clean_is_the_default_and_Safe_adds_the_folders_of_monsters(string id, PoeGame game) // EP-1, EP-2, EP-9
    {
        var patch = Patch(id, game);
        Assert.Equal(KeptChoice.Clean, patch.Choice);
        Assert.Null(patch.SaveSettings());
        var clean = patch.Kept.ToHashSet();

        patch.Choice = KeptChoice.Safe;

        Assert.Equal(KeptChoice.Safe, patch.Choice);
        string[] expected = ["metadata/effects/spells/monsters_effects", "metadata/monsters/monstermods"];
        Assert.Equal(id == "particles" ? [.. expected, "metadata/particles/monster_effects"] : expected, patch.Kept.Except(clean));
        Assert.Subset(patch.Kept.ToHashSet(), clean);
    }

    [Fact]
    public void Microtransactions_have_no_such_choice() // EP-1
    {
        var panel = new FoldersViewModel(Patch("mtx", PoeGame.PoE2));
        Assert.False(panel.HasChoices);
        Assert.Equal("4 kept", panel.Summary);
        panel.Patch.LoadSettings(new JsonObject { ["choice"] = "safe", ["keep"] = new JsonArray("metadata/effects/microtransactions/a") });
        Assert.Contains("metadata/effects/microtransactions/a", panel.Patch.Kept);
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Safe_gives_the_effects_of_monsters_their_originals_back(PoeGame which) // EP-6
    {
        using var game = new TestGame(Files());
        var before = Files();
        var (effects, particles) = Pair(which);
        game.Apply([effects.Patch, particles.Patch]);
        Assert.All(before, f => Assert.NotEqual(f.Value, game.Read(f.Key)));

        effects.IsSafe = true;
        particles.IsSafe = true;
        game.Apply([effects.Patch, particles.Patch]);

        Assert.Equal(("Safe", "Safe"), (effects.Summary, particles.Summary));
        Assert.All(before.Where(f => !f.Key.StartsWith(Skill, StringComparison.Ordinal)), f => Assert.Equal(f.Value, game.Read(f.Key)));
        Assert.All(before.Where(f => f.Key.StartsWith(Skill, StringComparison.Ordinal)), f => Assert.NotEqual(f.Value, game.Read(f.Key)));
    }

    [Fact]
    public void A_change_by_hand_makes_it_Custom_and_taking_it_back_names_it_again() // EP-3
    {
        var (effects, _) = Pair();
        foreach (var start in new[] { KeptChoice.Clean, KeptChoice.Safe })
        {
            effects.IsClean = start == KeptChoice.Clean;
            effects.IsSafe = start == KeptChoice.Safe;
            Add(effects, "metadata/effects/test_boss");
            Assert.True(effects.IsCustom);
            Assert.StartsWith("Custom, ", effects.Summary);

            effects.Kept.Single(k => k.Folder == "metadata/effects/test_boss").RemoveCommand.Execute(null);
            Assert.Equal(start, effects.Patch.Choice);
            Assert.Equal(start.ToString(), effects.Summary);
        }
    }

    [Theory, MemberData(nameof(Both))]
    public void Safe_is_saved_by_name_and_with_its_folders(string id, PoeGame game) // EP-4, EP-5
    {
        var patch = Patch(id, game);
        patch.Choice = KeptChoice.Safe;
        var saved = patch.SaveSettings()!;

        // A version that does not know the name reads the folders.
        Assert.Equal("safe", (string?)saved["choice"]);
        Assert.Equal(patch.SafeKept.Order(StringComparer.Ordinal), saved["keep"]!.AsArray().Select(n => (string)n!));
        Assert.False(saved.ContainsKey("dontKeep"));

        // Saved when Safe was shorter: the list of this version counts.
        var later = Patch(id, game);
        later.LoadSettings(new JsonObject { ["choice"] = "safe", ["keep"] = new JsonArray(patch.SafeKept[0]) });
        Assert.Equal(KeptChoice.Safe, later.Choice);
    }

    [Theory, MemberData(nameof(Both))]
    public void Settings_from_1_2_4_get_the_name_that_fits(string id, PoeGame game) // EP-5
    {
        var custom = Patch(id, game);
        custom.LoadSettings(new JsonObject { ["keep"] = new JsonArray("metadata/effects/test_boss") });
        Assert.Equal(KeptChoice.Custom, custom.Choice);
        Assert.Equal(custom.DefaultKept.Append("metadata/effects/test_boss").Order(StringComparer.Ordinal), custom.Kept);
        Assert.False(custom.SaveSettings()!.ContainsKey("choice"));

        var safe = Patch(id, game);
        safe.LoadSettings(new JsonObject { ["keep"] = new JsonArray([.. safe.SafeKept.Select(f => (JsonNode?)f)]) });
        Assert.Equal(KeptChoice.Safe, safe.Choice);
    }

    [Fact]
    public void An_unknown_name_is_ignored() // EP-5
    {
        foreach (var name in new JsonNode?[] { "later", 5, null, new JsonArray() })
        {
            var patch = Patch("effects", PoeGame.PoE2);
            patch.LoadSettings(new JsonObject { ["choice"] = name, ["keep"] = new JsonArray("metadata/effects/test_boss") });
            Assert.Contains("metadata/effects/test_boss", patch.Kept);
        }
    }

    [Fact]
    public void Custom_brings_the_last_own_list_back() // EP-7
    {
        var (effects, _) = Pair();
        Assert.False(effects.CanCustom);
        effects.IsCustom = true;
        Assert.True(effects.IsClean);

        Add(effects, "metadata/effects/test_boss");
        var own = effects.Patch.Kept.ToList();
        effects.IsSafe = true;
        effects.IsClean = true;
        Assert.True(effects.CanCustom);
        effects.IsCustom = true;
        Assert.Equal(own, effects.Patch.Kept);

        effects.ResetCommand.Execute(null);
        Assert.True(effects.IsClean);
        effects.IsSafe = true;
        effects.IsCustom = true;
        Assert.Equal(own, effects.Patch.Kept);
    }

    [Fact]
    public void Safe_in_one_patch_says_that_the_other_still_hides_its_part() // EP-8 and KT
    {
        var (effects, particles) = Pair();
        Assert.Null(effects.SafeNote);
        effects.IsSafe = true;
        Assert.Contains("frames per second", effects.ChoiceText);
        Assert.Equal("Particles is on Clean and still hides part of them.", effects.SafeNote);
        Assert.All(effects.Kept, k => Assert.Null(k.Note));

        effects.SafeInOtherCommand.Execute(null);
        Assert.True(particles.IsSafe);
        Assert.Null(effects.SafeNote);
        Assert.Null(particles.SafeNote);

        // The player's own list is never replaced from the other panel.
        Add(particles, "metadata/effects/test_boss");
        Assert.Null(effects.SafeNote);
    }

    [Theory]
    [InlineData(@"Metadata\Effects\Test_Boss\")]
    [InlineData(" metadata/effects/TEST_BOSS/ ")]
    public void A_folder_can_be_typed_with_capitals_or_backslashes(string typed)
    {
        var (effects, _) = Pair();
        Add(effects, typed);
        Assert.Contains("metadata/effects/test_boss", effects.Patch.Kept);
    }
}
