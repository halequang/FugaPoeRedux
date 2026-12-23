using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Kept folders by what they show. The FN rules are in docs/product/requirements.md.</summary>
public sealed class FolderNamesTests
{
    private const string Own = "metadata/effects/test_boss", Kulemak = "metadata/effects/spells/monsters_effects/league_abyss/kulemak";

    private static FolderSweepPatch Patch(string id = "effects", PoeGame game = PoeGame.PoE2) =>
        PatchCatalog.Create(game).OfType<FolderSweepPatch>().Single(p => p.Id == id);

    private static FolderGroupViewModel Group(FoldersViewModel panel, FolderGroup group) => panel.FolderGroups.Single(g => g.Group == group);

    public static TheoryData<string, PoeGame> All =>
        new(from id in new[] { "effects", "particles", "mtx" } from game in Enum.GetValues<PoeGame>() select (id, game));

    [Theory, MemberData(nameof(All))]
    public void Every_built_in_folder_is_in_one_group(string id, PoeGame game) // FN-1, FN-7
    {
        var patch = Patch(id, game);
        if (patch.SafeKept.Count > 0)
            patch.Choice = KeptChoice.Safe;
        var panel = new FoldersViewModel(patch);

        Assert.Equal(patch.Kept, panel.FolderGroups.SelectMany(g => g.Rows).Select(r => r.Folder).Order(StringComparer.Ordinal));
        Assert.Equal(patch.Kept.Count, panel.FolderGroups.Sum(g => g.Count));
        Assert.Empty(patch.Kept.Except(FolderNames.Folders));
    }

    [Fact]
    public void Groups_come_in_order_and_a_long_list_starts_closed() // FN-1
    {
        var panel = new FoldersViewModel(Patch());
        Assert.Equal(["Bosses", "Monsters", "Ground", "Portals and waypoints", "Leagues", "Skills", "Surroundings", "Other"], panel.FolderGroups.Select(g => g.Title));
        Assert.Equal([FolderGroup.Other], panel.FolderGroups.Where(g => g.IsOpen).Select(g => g.Group));
        Assert.All(new FoldersViewModel(Patch("mtx")).FolderGroups, g => Assert.True(g.IsOpen));

        var bosses = Group(panel, FolderGroup.Bosses);
        bosses.ToggleCommand.Execute(null);
        Assert.True(bosses.IsOpen);
        Assert.Equal("Kulemak", bosses.Rows.Single(r => r.Folder == Kulemak).Name);
    }

    [Fact]
    public void A_folder_of_the_player_is_under_Other_with_its_path_only() // FN-3
    {
        var panel = new FoldersViewModel(Patch()) { NewFolder = Own };
        panel.AddCommand.Execute(null);

        var row = Group(panel, FolderGroup.Other).Rows.Single(r => r.Folder == Own);
        Assert.Null(row.Name);
        row.RemoveCommand.Execute(null);
        Assert.DoesNotContain(Own, panel.Patch.Kept);
        Assert.DoesNotContain(row, Group(panel, FolderGroup.Other).Rows);
        Assert.Null(panel.Patch.SaveSettings()); // FN-6
    }

    [Fact]
    public void Taking_a_folder_off_the_list_lowers_the_number() // FN-1
    {
        var panel = new FoldersViewModel(Patch());
        var bosses = Group(panel, FolderGroup.Bosses);
        var before = bosses.Count;

        bosses.Rows.Single(r => r.Folder == Kulemak).RemoveCommand.Execute(null);

        Assert.Equal(before - 1, bosses.Count);
        Assert.Equal([Kulemak], panel.Patch.SaveSettings()!["dontKeep"]!.AsArray().Select(n => (string)n!));
    }

    [Fact]
    public void A_group_opens_once_for_a_folder_that_needs_a_decision()
    {
        var panel = new FoldersViewModel(Patch());
        var bosses = Group(panel, FolderGroup.Bosses);
        panel.Patch.Memory.Load(new JsonObject { ["gone"] = new JsonArray(Kulemak) });

        panel.ShowGone();
        Assert.True(bosses.IsOpen);
        Assert.Equal(Kulemak, bosses.Rows[0].Folder);

        bosses.ToggleCommand.Execute(null);
        panel.ShowGone();
        Assert.False(bosses.IsOpen);
    }

    [Theory]
    [InlineData("curse orbs", "metadata/particles/curses_02/orbs")]
    [InlineData("curses_02", "metadata/particles/curses_02/orbs")]
    [InlineData("EXPLODE rare", "metadata/particles/monster_effects/rare_explode")]
    [InlineData("explosion of", "metadata/particles/monster_effects/rare_explode")]
    public void Search_finds_the_name_and_the_path(string text, string expected) // FN-5
    {
        GameFolder[] folders = [.. new[] { "metadata/particles/curses_02/orbs", "metadata/particles/monster_effects/rare_explode", Own }.Select(f => new GameFolder(f, 1, 0, []))];
        Assert.Equal([expected], GameFolders.Find(folders, text).Select(f => f.Path));
    }
}
