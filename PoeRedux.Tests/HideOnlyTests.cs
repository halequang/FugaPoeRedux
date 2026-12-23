using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>"Hide only" in Effects and Particles. The HO rules are in docs/product/requirements.md.</summary>
public class HideOnlyTests
{
    private const string Skill = "metadata/effects/spells/test_nova", Longer = "metadata/effects/spells/test_nova_big", Other = "metadata/effects/spells/test_skill";
    private const string Shop = "metadata/effects/microtransactions/test_nova";

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    private static Dictionary<string, byte[]> Files(params string[] folders) => folders
        .SelectMany(f => new[] { f + "/deep/x.epk", f + "/x.pet" }).ToDictionary(p => p, p => Utf16("1 " + p));

    private static Dictionary<string, byte[]> Files() => Files(Skill, Longer, Other, Shop);

    private static FolderSweepPatch Patch(string id = "effects", PoeGame game = PoeGame.PoE2) =>
        PatchCatalog.Create(game).OfType<FolderSweepPatch>().Single(p => p.Id == id);

    private static FolderSweepPatch Only(params string[] folders)
    {
        var patch = Patch();
        patch.Choice = KeptChoice.Only;
        patch.Hidden.UnionWith(folders);
        return patch;
    }

    private static (FoldersViewModel Effects, FoldersViewModel Particles) Pair()
    {
        var effects = new FoldersViewModel(Patch("effects")) { IsOn = true };
        var particles = new FoldersViewModel(Patch("particles")) { IsOn = true };
        FoldersViewModel.Pair([effects, particles]);
        return (effects, particles);
    }

    private static void Add(FoldersViewModel panel, string folder)
    {
        panel.NewFolder = folder;
        Assert.True(panel.AddCommand.CanExecute(null));
        panel.AddCommand.Execute(null);
    }

    private static string[] Changed(TestGame game) =>
        [.. Files().Where(f => !f.Value.AsSpan().SequenceEqual(game.Read(f.Key))).Select(f => f.Key).Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Only_files_under_the_folder_change(PoeGame which) // HO-1, HO-3
    {
        using var game = new TestGame(Files());
        var patch = Patch(game: which);
        patch.Choice = KeptChoice.Only;
        patch.Hidden.Add(Skill + "/");

        var result = game.Apply(patch);

        Assert.Equal([Skill + "/deep/x.epk"], Changed(game));
        Assert.Empty(result.PatchesThatFoundNothing);
    }

    [Fact]
    public void A_folder_matches_by_the_start_of_the_path_and_shop_effects_stay() // HO-3
    {
        using var game = new TestGame(Files());

        game.Apply(Only(Skill, Shop));

        Assert.Equal(new[] { Skill + "/deep/x.epk", Longer + "/deep/x.epk" }.Order(StringComparer.Ordinal), Changed(game));
    }

    [Fact]
    public void Kept_folders_do_not_matter_for_it()
    {
        using var game = new TestGame(Files());
        var patch = Only(Other);
        patch.Kept.Add(Other);

        game.Apply(patch);

        Assert.Equal([Other + "/deep/x.epk"], Changed(game));
    }

    [Fact]
    public void Going_from_one_way_to_the_other_restores_what_is_no_longer_hidden() // HO-2
    {
        using var game = new TestGame(Files());
        var patch = Patch();
        game.Apply(patch);
        Assert.Contains(Other + "/deep/x.epk", Changed(game));

        patch.Choice = KeptChoice.Only;
        patch.Hidden.Add(Other);
        game.Apply(patch);
        Assert.Equal([Other + "/deep/x.epk"], Changed(game));

        patch.Hidden.Clear(); // HO-4: nothing is hidden
        var result = game.Apply(patch);
        Assert.Empty(Changed(game));
        Assert.EndsWith("Effects has nothing chosen", MainWindowViewModel.AppliedNotice([patch], result).Text);
    }

    [Fact]
    public void Neither_list_is_lost_also_not_in_the_settings() // HO-2
    {
        foreach (var start in new[] { KeptChoice.Clean, KeptChoice.Safe, KeptChoice.Custom })
        {
            var patch = Patch();
            patch.Choice = start;
            if (start == KeptChoice.Custom)
                patch.Kept.Add("metadata/effects/test_boss");
            var kept = patch.Kept.ToList();
            patch.Choice = KeptChoice.Only;
            patch.Hidden.Add(Skill);

            var loaded = Patch();
            loaded.LoadSettings(patch.SaveSettings()!);
            Assert.Equal((KeptChoice.Only, start), (loaded.Choice, loaded.KeptAs));
            Assert.Equal(kept, loaded.Kept);
            Assert.Equal([Skill], loaded.Hidden);

            // The panel finds the way back after a restart, and the other list stays saved.
            var panel = new FoldersViewModel(loaded);
            Assert.True(panel.IsOnly);
            if (start == KeptChoice.Custom) panel.IsCustom = true;
            else if (start == KeptChoice.Safe) panel.IsSafe = true;
            else panel.IsClean = true;
            Assert.Equal(kept, loaded.Kept);
            Assert.Equal(start, loaded.Choice);
            Assert.Equal([Skill], loaded.Hidden);
        }
    }

    [Fact]
    public void Older_and_invalid_settings_hide_everything_except_the_list() // HO-5
    {
        foreach (var json in new JsonObject[]
        {
            new() { ["keep"] = new JsonArray("metadata/effects/test_boss") },
            new() { ["hideOnly"] = "yes", ["hide"] = new JsonArray(5, "c:/x", "metadata/", null) },
            new() { ["hide"] = 7 },
        })
        {
            var patch = Patch();
            patch.LoadSettings(json);
            Assert.False(patch.HidesOnly);
            Assert.Empty(patch.Hidden);
        }

        var shop = Patch("mtx");
        shop.LoadSettings(new JsonObject { ["hideOnly"] = true, ["hide"] = new JsonArray(Shop) });
        Assert.False(shop.HidesOnly);
    }

    [Fact]
    public void The_list_that_waits_is_not_a_change_in_the_game() // applied-state
    {
        var patch = Patch();
        var applied = AppliedState.Of("C:/x", [patch]);

        patch.Choice = KeptChoice.Only;
        patch.Hidden.Add(Skill);
        Assert.True(applied.Waits(patch, true, "C:/x", false));

        patch.Choice = KeptChoice.Clean;
        Assert.False(applied.Waits(patch, true, "C:/x", false));
    }

    [Fact]
    public void An_empty_list_says_so_and_Reset_can_be_undone() // HO-4
    {
        var panel = new FoldersViewModel(Patch());
        var row = new PatchItemViewModel(panel.Patch, panel) { IsSelected = true };
        panel.IsOnly = true;
        Assert.Equal("nothing chosen", row.Summary);
        Add(panel, Skill);
        Assert.Equal(("hides 1 folder", "HIDDEN FOLDERS", 1), (row.Summary, panel.ListTitle, panel.KeptCount));

        panel.ResetCommand.Execute(null);
        Assert.Equal((true, 0), (panel.IsClean, panel.Patch.Hidden.Count));
        panel.ResetCommand.Execute(null);
        Assert.True(panel.IsOnly);
        Assert.Equal([Skill], panel.Kept.Select(k => k.Folder));
    }

    [Fact]
    public void A_folder_to_hide_never_lands_among_those_the_other_patch_keeps()
    {
        var (effects, particles) = Pair();
        var kept = particles.Patch.Kept.ToList();
        effects.IsOnly = true;
        Assert.False(effects.ShowAlso);
        Add(effects, Skill);
        Assert.Equal(kept, particles.Patch.Kept);
        Assert.Equal("Particles still hides everything except its own list.", effects.OnlyNote);

        particles.Patch.Hidden.Add(Other);
        effects.OnlyInOtherCommand.Execute(null);
        Assert.True(particles.IsOnly);
        Assert.Equal([Skill, Other], particles.Patch.Hidden);
        Assert.Equal(kept, particles.Patch.Kept);
        Assert.Null(effects.OnlyNote);

        particles.IsOn = false;
        Assert.Equal(("Particles is off, so its part of these effects stays.", null), (effects.OnlyNote, effects.OnlyAction));
    }

    [Fact]
    public void Both_lists_can_be_brought_in_line()
    {
        var (effects, particles) = Pair();
        effects.IsOnly = true;
        particles.IsOnly = true;
        effects.AddToBoth = false;
        Add(effects, Skill);
        var row = effects.Kept.Single();
        Assert.Equal(("Particles still shows its particles.", "Hide in Particles"), (row.Note, row.NoteAction));

        row.FollowInOtherCommand.Execute(null);
        Assert.Equal([Skill], particles.Patch.Hidden);
        Assert.Null(row.Note);

        row.RemoveCommand.Execute(null);
        Assert.Equal(("Still hidden in Particles.", "Also stop in Particles"), (row.Note, row.NoteAction));
        row.FollowInOtherCommand.Execute(null);
        Assert.Empty(particles.Patch.Hidden);
        Assert.Empty(effects.Kept);
    }

    [Fact]
    public void A_hidden_folder_that_is_not_in_the_game_is_named()
    {
        using var game = new TestGame(Files(Skill, Other));
        var patch = Only(Skill, Other);
        Notice Apply()
        {
            var result = game.Apply(patch);
            ChoiceMemory.Remember([patch], result);
            return MainWindowViewModel.AppliedNotice([patch], result);
        }
        Assert.Equal(NoticeKind.Success, Apply().Kind);

        game.Install(Files(Other));
        Assert.EndsWith($"1 folder you hide is no longer in the game: {Skill}. Its effects may show again", Apply().Text);

        patch.Hidden.Remove(Other);
        Assert.EndsWith("Effects: none of the folders to hide has files in this game", Apply().Text);
    }
}
