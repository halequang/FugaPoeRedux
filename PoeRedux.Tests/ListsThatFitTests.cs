using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Built-in folders that this game does not have. The LF rules are in docs/product/requirements.md.</summary>
public class ListsThatFitTests
{
    private const string Items = "metadata/items", Quest = "metadata/effects/quest", Own = "metadata/effects/my_own", Hidden = "metadata/effects/test_other/x.epk";
    private const string Cloud = "metadata/effects/spells/monsters_effects/league_ultimatum/mechanics/poison_cloud.ao";

    private static Dictionary<string, byte[]> Files(params string[] paths) =>
        paths.ToDictionary(p => p, p => (byte[])[0xFF, 0xFE, .. Encoding.Unicode.GetBytes("1 " + p)]);

    private static TestGame Game() => new(Files(Items + "/a.epk", Quest + "/b.epk", Quest + "/c.pet", Cloud, Hidden));

    private static (FoldersViewModel Effects, FoldersViewModel Particles) Panels()
    {
        var panels = PatchCatalog.Create(PoeGame.PoE1).OfType<FolderSweepPatch>().ToDictionary(p => p.Id, p => new FoldersViewModel(p) { IsOn = true });
        FoldersViewModel.Pair(panels.Values);
        return (panels["effects"], panels["particles"]);
    }

    private sealed class Turns : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<Action> _posted = [];
        public override void Post(SendOrPostCallback d, object? state) => _posted.Add(() => d(state));
        public void Next() => _posted.Take(TestContext.Current.CancellationToken)();
    }

    // The end of the read changes the same rows as the click.
    private static async Task CheckAsync(FoldersViewModel panel)
    {
        await OneAtATime.Do(() => panel.CheckCommand.Execute(null));
        await panel.Reading;
    }

    private static string[] Shown(FoldersViewModel panel) => [.. panel.FolderGroups.SelectMany(g => g.Rows).Select(r => r.Folder).Order(StringComparer.Ordinal)];

    private static void Apply(TestGame game, params IPatch[] patches) => ChoiceMemory.Remember(patches, game.Apply(patches));

    [Fact]
    public async Task Only_folders_of_the_game_are_in_the_groups() // LF-1, LF-3, LF-4
    {
        using var game = Game();
        var (effects, particles) = Panels();
        var all = effects.Patch.Kept.Count;
        await effects.LoadAsync(game.IndexPath);
        await CheckAsync(effects);

        Assert.Equal([Quest, Cloud, Items], Shown(effects));
        Assert.Equal((3, "3", all - 3, false), (effects.KeptCount, effects.ListCount, effects.Missing.Count, effects.Missing.IsOpen));
        Assert.Empty(Shown(particles)); // its list does not have the folder with c.pet
        Assert.Null(effects.CheckNote);
        Assert.Equal(all, effects.Patch.Kept.Count);
        Assert.Null(effects.Patch.SaveSettings());
        Assert.Equal("Clean", effects.Summary);
    }

    [Fact]
    public void An_Apply_finds_out_without_another_read_and_it_is_saved() // LF-1, LF-5
    {
        using var game = Game();
        var (effects, _) = Panels();
        Apply(game, effects.Patch);
        effects.ShowGone();
        Assert.Equal([Quest, Cloud, Items], Shown(effects));

        var later = Panels().Effects;
        later.Patch.Memory.Load((JsonObject)JsonNode.Parse(effects.Patch.Memory.ToJson()!.ToJsonString())!);
        later.Reload();
        Assert.Equal([Quest, Cloud, Items], Shown(later));

        // A folder that comes back with a league.
        game.Install(Files(Items + "/a.epk", "metadata/npc/d.epk", Hidden));
        Apply(game, later.Patch);
        later.ShowGone();
        Assert.Contains("metadata/npc", Shown(later)); // LF-4
        Assert.Contains(Quest, Shown(later)); // gone, so it needs a decision
        Assert.DoesNotContain(later.Missing.Rows, r => r.Folder == Quest);
    }

    [Fact]
    public async Task Folders_of_the_player_are_always_shown() // LF-2
    {
        using var game = Game();
        var (effects, _) = Panels();
        effects.NewFolder = Own;
        effects.AddCommand.Execute(null);
        await effects.LoadAsync(game.IndexPath);
        await CheckAsync(effects);
        Assert.Contains(Own, Shown(effects));
        Assert.Equal("Custom, 4 kept", effects.Summary);

        effects.IsOnly = true;
        effects.NewFolder = "metadata/npc";
        effects.AddCommand.Execute(null);
        Assert.Equal(["metadata/npc"], Shown(effects));
        Assert.Empty(effects.Missing.Rows);
        Assert.Null(effects.CheckNote);
    }

    [Fact]
    public async Task The_whole_list_is_shown_until_the_player_asks() // LF-5, FS-8
    {
        using var game = Game();
        var (effects, _) = Panels();
        var all = effects.Patch.Kept.Count;
        Assert.Null(effects.CheckNote); // no game file
        await effects.LoadAsync(game.IndexPath);

        Assert.Same(Task.CompletedTask, effects.Reading);
        Assert.Equal((all, 0), (Shown(effects).Length, effects.Missing.Rows.Count));
        Assert.Equal(("Some of these may not be in this game.", true), (effects.CheckNote, effects.CanCheck));

        // As in the window, the result waits for its turn on the thread that asked. Otherwise this small read can be done at once.
        var window = new Turns();
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(window);
        effects.CheckCommand.Execute(null);
        SynchronizationContext.SetSynchronizationContext(before);
        Assert.StartsWith("Reading", effects.CheckNote);
        Assert.False(effects.CanCheck);
        Assert.Equal(all, Shown(effects).Length);
        window.Next();
        await effects.Reading;
        Assert.Equal(3, Shown(effects).Length);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_keeps_the_list_and_can_be_tried_again() // LF-5
    {
        using var game = Game();
        var (effects, _) = Panels();
        var good = File.ReadAllBytes(game.IndexPath);
        File.WriteAllBytes(game.IndexPath, [1, 2, 3]);
        await effects.LoadAsync(game.IndexPath);
        await CheckAsync(effects);
        Assert.StartsWith("Cannot read the folders of the game: ", effects.CheckNote);
        Assert.True(effects.CanCheck);
        Assert.Empty(effects.Missing.Rows);

        File.WriteAllBytes(game.IndexPath, good);
        await CheckAsync(effects);
        Assert.Null(effects.CheckNote);
        Assert.NotEmpty(effects.Missing.Rows);
    }

    [Fact]
    public async Task Apply_writes_the_same_with_and_without_the_look() // LF-4
    {
        using var game = Game();
        var (effects, _) = Panels();
        var before = game.Apply([Panels().Effects.Patch]);
        await effects.LoadAsync(game.IndexPath);
        await CheckAsync(effects);
        var after = game.Apply([effects.Patch]);
        Assert.Equal(before.FilesChecked, after.FilesChecked);
        Assert.Equal(0, after.FilesWritten);
    }
}
