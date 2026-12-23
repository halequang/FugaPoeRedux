using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Kept folders and colored lines that a game update removed. The GC rules are in docs/product/requirements.md.</summary>
public class GoneChoicesTests
{
    private const string Boss = "metadata/effects/test_boss", Moved = "metadata/effects/moved_boss", Other = "metadata/effects/test_other";
    private const string NewPlace = ". A newer PoeRedux may know the new place";

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    private static Dictionary<string, byte[]> Files(params string[] paths) => paths.Append(Other + "/x.epk").Append(Other + "/x.pet")
        .ToDictionary(p => p, p => Utf16("1 " + p));

    private static Effects Keep(params string[] folders)
    {
        var patch = new Effects();
        patch.Kept.Clear();
        patch.Kept.UnionWith(folders);
        return patch;
    }

    /// <summary>What the window does for an Apply that succeeded.</summary>
    private static Notice Apply(TestGame game, params IPatch[] patches)
    {
        var result = game.Apply(patches);
        ChoiceMemory.Remember(patches, result);
        return MainWindowViewModel.AppliedNotice(patches, result);
    }

    [Fact]
    public void A_moved_folder_is_named_once() // GC-1, GC-3, GC-5
    {
        using var game = new TestGame(Files(Boss + "/x.epk"));
        var effects = Keep(Boss);
        Assert.Equal(NoticeKind.Success, Apply(game, effects).Kind);

        game.Install(Files(Moved + "/x.epk"));
        var notice = Apply(game, effects);

        Assert.Equal(NoticeKind.Warning, notice.Kind);
        Assert.EndsWith($". 1 folder you kept is no longer in the game: {Boss}. Its effects may be hidden", notice.Text);
        Assert.Equal(NoticeKind.Success, Apply(game, effects).Kind);
        Assert.True(effects.Memory.IsGone(Boss));
        Assert.Contains(Boss, effects.Kept); // GC-4: never removed by itself
    }

    [Fact]
    public void One_that_comes_back_is_no_longer_gone_and_can_go_again() // GC-5
    {
        using var game = new TestGame(Files(Boss + "/x.epk"));
        var effects = Keep(Boss);
        Apply(game, effects);
        game.Install(Files());
        Apply(game, effects);

        game.Install(Files(Boss + "/x.epk"));
        Assert.Equal(NoticeKind.Success, Apply(game, effects).Kind);
        Assert.False(effects.Memory.IsGone(Boss));

        game.Install(Files());
        Assert.Equal(NoticeKind.Warning, Apply(game, effects).Kind);
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Defaults_the_game_never_had_are_not_reported(PoeGame which) // GC-1
    {
        using var game = new TestGame(Files());
        IPatch[] patches = [new Effects(which), new Particles(which), new Mtx()];

        Apply(game, patches);
        var notice = Apply(game, patches);

        Assert.DoesNotContain("no longer", notice.Text);
        Assert.All(patches.Cast<IGameChoices>(), p => Assert.Empty(p.Memory.Gone));
    }

    [Fact]
    public void A_default_folder_adds_that_a_newer_version_may_help() // GC-6
    {
        using var game = new TestGame(Files("metadata/effects/environment/breach/x.epk"));
        var effects = new Effects();
        Apply(game, effects);
        game.Install(Files());

        Assert.EndsWith(". Its effects may be hidden" + NewPlace, Apply(game, effects).Text);
    }

    [Theory]
    [InlineData("metadata/effects/test_boss/a/b/x.epk", true)]
    [InlineData("metadata/effects/test_boss_room/x.ao", true)] // the start of the path is enough
    [InlineData("metadata/effects/test_boss/x.pet", false)] // a file of Particles
    [InlineData("metadata/effects/test_bos/x.epk", false)]
    public void Folders_match_as_the_patch_matches_them(string file, bool found) // GC-2
    {
        using var game = new TestGame(Files(file));
        var effects = Keep(Boss);
        game.Apply(effects);
        Assert.Equal(found, effects.Search!.Found(Boss));
    }

    [Fact]
    public void Entries_inside_each_other_and_single_files_are_found_too() // GC-2
    {
        using var game = new TestGame(Files(Boss + "/a.epk", Boss + "/deep/x.epk", Other + "/single.ao"));
        var effects = Keep(Boss, Boss + "/deep", Boss + "/deeper", Other + "/single.ao");
        game.Apply(effects);
        Assert.Equal([Boss, Boss + "/deep", Other + "/single.ao"], effects.Search!.Chosen.Where(effects.Search.Found).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void More_than_three_folders_are_counted_and_one_kept_twice_counts_once() // GC-3
    {
        var folders = "abcde".Select(c => "metadata/effects/boss_" + c).ToArray();
        using var game = new TestGame(Files([.. folders.Select(f => f + "/x.epk"), folders[0] + "/x.pet"]));
        var particles = new Particles();
        particles.Kept.Clear();
        particles.Kept.Add(folders[0]);
        IPatch[] patches = [Keep(folders), particles];
        Apply(game, patches);
        game.Install(Files());

        Assert.EndsWith($". 5 folders you kept are no longer in the game: {string.Join(", ", folders.Take(3))} and 2 more. Their effects may be hidden",
            Apply(game, patches).Text);
    }

    [Fact]
    public void A_failed_apply_changes_nothing_that_is_remembered() // GC-8
    {
        using var game = new TestGame(Files(Boss + "/x.epk"));
        var effects = Keep(Boss);
        Apply(game, effects);
        game.Install(Files());

        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(PatchStage.Writing), effects));

        Assert.False(effects.Memory.IsGone(Boss));
        Assert.Contains(Boss, Apply(game, effects).Text);
    }

    [Fact]
    public void It_is_remembered_for_each_game_after_a_restart() // GC-1
    {
        using var game = new TestGame(Files(Boss + "/x.epk", Moved + "/x.epk"));
        var effects = Keep(Boss, Moved);
        Apply(game, effects);
        game.Install(Files(Moved + "/x.epk"));
        Apply(game, effects);
        AppSettings.FilePath = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "settings.json");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).CaptureFrom([effects], ["effects"]);
        settings.Save();

        var (one, two) = (new Effects(), new Effects(PoeGame.PoE2));
        AppSettings.Load().For(PoeGame.PoE1).ApplyTo([one]);
        AppSettings.Load().For(PoeGame.PoE2).ApplyTo([two]);

        Assert.Equal([Boss], one.Memory.Gone);
        Assert.Empty(two.Memory.Gone);
        game.Install(Files());
        Assert.Contains("1 folder you kept is no longer in the game: " + Moved, Apply(game, one).Text);
    }

    [Theory]
    [InlineData("""{ "seen": 1, "gone": "x" }""")]
    [InlineData("""{ "seen": [1, null, {}], "gone": [[]] }""")]
    public void Invalid_memory_is_ignored(string json)
    {
        var memory = new ChoiceMemory();
        memory.Load(JsonNode.Parse(json)!.AsObject());
        Assert.Null(memory.ToJson());
    }

    [Fact]
    public void The_panel_shows_gone_folders_first_until_they_are_removed() // GC-4
    {
        using var game = new TestGame(Files(Boss + "/x.epk"));
        var effects = Keep("metadata/aaa", Boss);
        var panel = new FoldersViewModel(effects);
        Apply(game, effects);
        game.Install(Files());
        Apply(game, effects);

        panel.ShowGone();

        Assert.Equal([Boss, "metadata/aaa"], panel.Kept.Select(k => k.Folder));
        Assert.Equal(("No longer in the game.", null), (panel.Kept[0].Note, panel.Kept[0].NoteAction));
        Assert.Equal("1 kept folder is no longer in the game", panel.GoneText);

        panel.RemoveGoneCommand.Execute(null);

        Assert.Null(panel.GoneText);
        Assert.Equal(["metadata/aaa"], effects.Kept);
        Assert.Equal(["metadata/aaa"], panel.Kept.Select(k => k.Folder));
    }

    [Fact]
    public void A_reset_and_its_undo_keep_the_mark() // with undo-reset
    {
        using var game = new TestGame(Files(Boss + "/x.epk"));
        var effects = new Effects();
        effects.Kept.Add(Boss);
        Apply(game, effects);
        game.Install(Files());
        Apply(game, effects);
        var panel = new FoldersViewModel(effects);

        panel.ResetCommand.Execute(null);
        Assert.Null(panel.GoneText);
        panel.ResetCommand.Execute(null);

        Assert.Equal("1 kept folder is no longer in the game", panel.GoneText);
        Assert.Equal(Boss, panel.Kept[0].Folder);
    }

    private const string Descriptions = "data/statdescriptions/map_stat_descriptions.csd";

    private static Dictionary<string, byte[]> Lines(params string[] keys) => new()
    {
        [Descriptions] = Utf16(string.Concat(keys.Select(k => $"description\r\n\t1 {k}\r\n\t1\r\n\t\t# \"{k} text\"\r\n"))),
    };

    private static ColorMods Color(params string[] keys)
    {
        var patch = new ColorMods(PoeGame.PoE2);
        patch.Choices.Clear();
        foreach (var key in keys)
            patch.Choices[key] = new ModLineChoice(true, patch.Groups[0].Id);
        return patch;
    }

    [Fact]
    public void The_other_lines_are_colored_and_the_missing_ones_counted() // GC-3
    {
        using var game = new TestGame(Lines("a", "b", "c"));
        var mods = Color("a", "b", "c", "never");
        Assert.Equal(NoticeKind.Success, Apply(game, mods).Kind);

        game.Install(Lines("a", "renamed"));
        var notice = Apply(game, mods);

        Assert.Contains("<rgb(", Encoding.Unicode.GetString(game.Read(Descriptions)!));
        Assert.Equal(NoticeKind.Warning, notice.Kind);
        Assert.EndsWith(". 2 colored lines are no longer in the game", notice.Text);
        Assert.Equal(["b", "c"], mods.GoneLines);
        Assert.Equal(NoticeKind.Success, Apply(game, mods).Kind);
    }

    [Fact]
    public void A_line_that_is_off_is_not_reported() // only colored lines
    {
        using var game = new TestGame(Lines("a", "b"));
        var mods = Color("a", "b");
        mods.Choices["b"] = mods.Choices["b"] with { Enabled = false };
        Apply(game, mods);
        game.Install(Lines("a"));
        Assert.Equal(NoticeKind.Success, Apply(game, mods).Kind);
    }

    [Fact]
    public void Gone_lines_are_shown_by_key_and_can_be_removed() // GC-4
    {
        var added = "zzz_test";
        var mods = new ColorMods(PoeGame.PoE2);
        var builtIn = mods.Choices.Keys.First();
        mods.Choices[added] = new ModLineChoice(true, mods.Groups[0].Id);
        using var game = new TestGame(Lines("other", builtIn, added));
        Apply(game, mods);
        game.Install(Lines("other"));
        Assert.EndsWith(". 2 colored lines are no longer in the game" + NewPlace, Apply(game, mods).Text);
        var panel = new ColorModsViewModel(mods);
        Assert.Equal([builtIn, added], panel.GoneLines.Select(l => l.Key));

        panel.GoneLines[1].RemoveCommand.Execute(null);
        Assert.Equal([builtIn], panel.GoneLines.Select(l => l.Key));
        Assert.False(mods.Choices.ContainsKey(added));

        panel.RemoveAllGoneCommand.Execute(null);
        Assert.False(panel.HasGoneLines);
        Assert.False(mods.Choices[builtIn].Enabled);
        var saved = new ColorMods(PoeGame.PoE2);
        saved.LoadSettings(mods.SaveSettings()!);
        Assert.False(saved.Choices[builtIn].Enabled); // stays removed after a restart
    }
}
