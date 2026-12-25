using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Finding a folder of the game by name. The FS rules are in docs/product/requirements.md.</summary>
public class FolderSearchTests
{
    private const string Boss = "metadata/effects/test_ritual/boss";

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    private static Dictionary<string, byte[]> Files(params string[] paths) => paths.ToDictionary(p => p, p => Utf16("1 " + p));

    private static readonly string[] Game =
    [
        Boss + "/a.epk", Boss + "/deep/b.epk", Boss + "/c.pet", Boss + "/sound.ogg",
        Boss + "_room/d.epk", Boss + "_room/e.epk", Boss + ".epk", Boss + "-x/f.epk",
        "metadata/effects/test_ritual/other/g.epk",
        "metadata/effects/microtransactions/test_ritual/h.epk",
        "metadata/particles/test_ritual/i.pet",
        "metadata/poeredux/test_ritual/j.epk",
        "art/test_ritual/k.epk",
    ];

    private static (FoldersViewModel Effects, FoldersViewModel Particles, FoldersViewModel Mtx) Panels(PoeGame game = PoeGame.PoE1)
    {
        var panels = PatchCatalog.Create(game).OfType<FolderSweepPatch>().ToDictionary(p => p.Id, p => new FoldersViewModel(p) { IsOn = true });
        FoldersViewModel.Pair(panels.Values);
        return (panels["effects"], panels["particles"], panels["mtx"]);
    }

    private static async Task<FoldersViewModel> SearchAsync(FoldersViewModel panel, TestGame game, string text)
    {
        // The end of the read changes the same rows as the typing.
        await OneAtATime.Do(() =>
        {
            panel.LoadAsync(game.IndexPath);
            panel.NewFolder = text;
        });
        await panel.Reading;
        return panel;
    }

    private static string[] Paths(FoldersViewModel panel) => [.. panel.Found.Select(f => f.Folder)];

    [Theory]
    [InlineData("ritual boss")]
    [InlineData("  BOSS   Test_Ritual ")]
    [InlineData(@"Metadata\Effects\test_ritual\boss")]
    public async Task Every_word_must_be_in_the_path(string text) // FS-1, FS-6
    {
        using var game = new TestGame(Files(Game));
        var panel = await SearchAsync(Panels().Effects, game, text);
        Assert.Equal([Boss, Boss + "-x", Boss + "/deep", Boss + "_room"], Paths(panel));
        Assert.Equal(("FOLDERS IN THE GAME", "4"), (panel.ListTitle, panel.ListCount));
    }

    [Fact]
    public async Task Each_patch_lists_only_folders_with_its_own_files() // FS-2, FS-5
    {
        using var game = new TestGame(Files(Game));
        var (effects, particles, mtx) = Panels();
        Assert.Equal(["metadata/effects/test_ritual", Boss, "metadata/effects/test_ritual/other", Boss + "-x", Boss + "/deep", Boss + "_room"],
            Paths(await SearchAsync(effects, game, "test_ritual")));
        Assert.Equal(["metadata/effects/test_ritual", "metadata/particles/test_ritual", Boss], Paths(await SearchAsync(particles, game, "test_ritual")));
        Assert.Equal(["metadata/effects/microtransactions/test_ritual"], Paths(await SearchAsync(mtx, game, "test_ritual")));
    }

    [Fact]
    public async Task The_numbers_are_what_keeping_the_folder_keeps() // FS-2, FS-3
    {
        using var game = new TestGame(Files(Game));
        var (effects, particles, _) = Panels();
        var row = (await SearchAsync(effects, game, "boss")).Found[0];
        Assert.Equal("2 files, 1 in Particles", row.Count);
        Assert.Equal("Also keeps 3 others that start the same, such as boss-x, 4 files", row.More);
        Assert.Equal("Also keeps a, 1 file", new FoundFolderViewModel(new GameFolder("x", 1, 1, ["a"]), effects).More);

        row.KeepCommand.Execute(null);
        game.Apply([effects.Patch, particles.Patch]);

        var before = Files(Game);
        var kept = Game.Where(f => f.EndsWith(".epk", StringComparison.Ordinal) && before[f].SequenceEqual(game.Read(f)!)).ToList();
        // The ones outside the patches are not its files.
        Assert.Equal(2 + 4, kept.Count(f => f.StartsWith(Boss, StringComparison.Ordinal)));
        Assert.DoesNotContain("metadata/effects/test_ritual/other/g.epk", kept);
        Assert.Equal(before[Boss + "/c.pet"], game.Read(Boss + "/c.pet"));
    }

    [Fact]
    public async Task Kept_folders_are_marked_also_through_one_above() // FS-4
    {
        using var game = new TestGame(Files(Game));
        var panel = await SearchAsync(Panels().Effects, game, "boss");
        Assert.All(panel.Found, f => Assert.True(f.CanKeep));

        panel.Found[0].KeepCommand.Execute(null);

        Assert.True(panel.IsSearching);
        Assert.Contains(Boss, panel.Patch.Kept);
        Assert.Equal(("Kept", true), (panel.Found[0].KeptText, panel.Found[0].CanStop));
        Assert.All(panel.Found.Skip(1), f => Assert.Equal(("Kept with " + Boss, false, false), (f.KeptText, f.CanKeep, f.CanStop)));

        panel.Found[0].StopCommand.Execute(null);
        Assert.DoesNotContain(Boss, panel.Patch.Kept);
        Assert.All(panel.Found, f => Assert.True(f.CanKeep));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_box_for_the_other_patch_counts_here_too(bool both) // KT-1
    {
        using var game = new TestGame(Files(Game));
        var (effects, particles, _) = Panels();
        effects.AddToBoth = both;
        (await SearchAsync(effects, game, "boss")).Found[0].KeepCommand.Execute(null);
        Assert.True(effects.CanAlso);
        Assert.Equal(both, particles.Patch.Kept.Contains(Boss));
    }

    [Fact]
    public async Task At_most_100_are_shown_with_the_number_of_the_others() // FS-6
    {
        using var game = new TestGame(Files([.. Enumerable.Range(0, 130).Select(i => $"metadata/effects/many/f{i:000}/a.epk")]));
        var panel = await SearchAsync(Panels().Effects, game, "many/f");
        Assert.Equal((100, "130"), (panel.Found.Count, panel.ListCount));
        Assert.Equal("And 30 more. Another word makes the list shorter.", panel.SearchNote);
    }

    [Fact]
    public async Task A_full_path_can_still_be_added() // FS-7
    {
        using var game = new TestGame(Files(Game));
        var panel = await SearchAsync(Panels().Effects, game, "metadata/effects/not_there");
        Assert.Equal("Effects has no files in a folder like this.", panel.SearchNote);
        panel.AddCommand.Execute(null);
        Assert.Contains("metadata/effects/not_there", panel.Patch.Kept);
        Assert.False(panel.IsSearching);

        panel.NewFolder = "ritual";
        Assert.False(panel.AddCommand.CanExecute(null));
        panel.ClearSearchCommand.Execute(null);
        Assert.Equal(("KEPT FOLDERS", $"{panel.KeptCount}"), (panel.ListTitle, panel.ListCount));
    }

    [Fact]
    public async Task The_game_is_read_once_for_all_panels_and_only_when_searched() // FS-8
    {
        using var game = new TestGame(Files(Game));
        var (effects, particles, _) = Panels();
        await effects.LoadAsync(game.IndexPath);
        Assert.Same(Task.CompletedTask, effects.Reading);

        // As a running game holds its files.
        using (new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            await SearchAsync(effects, game, "boss");
        var read = effects.Reading;
        effects.NewFolder = "ritual";
        await SearchAsync(particles, game, "boss");
        Assert.Same(read, effects.Reading);
        Assert.Same(read, particles.Reading);

        // An update changes the file, and with it the list.
        game.Install(Files("metadata/effects/new_ritual/a.epk"));
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(["metadata/effects/new_ritual"], Paths(await SearchAsync(effects, game, "new")));
    }

    [Fact]
    public async Task Without_a_game_that_can_be_read_it_says_so() // FS-7, FS-8
    {
        using var game = new TestGame(Files(Game));
        var panel = Panels().Effects;
        await panel.LoadAsync(null);
        panel.NewFolder = "ritual";
        Assert.StartsWith("Choose the game file", panel.SearchNote);

        var broken = game.IndexPath + ".broken.bin";
        File.WriteAllText(broken, "no index");
        await OneAtATime.Do(() => panel.LoadAsync(broken));
        await panel.Reading;
        Assert.StartsWith("Cannot read the folders of the game: ", panel.SearchNote);

        await SearchAsync(panel, game, "boss");
        Assert.Null(panel.SearchNote);
        Assert.NotEmpty(panel.Found);
    }

    [Fact]
    public async Task What_only_the_other_patch_has_is_told()
    {
        using var game = new TestGame(Files(Game));
        var panel = await SearchAsync(Panels().Effects, game, "particles/test");
        Assert.Equal("Effects has no files in a folder like this. Particles has 1.", panel.SearchNote);
    }
}
