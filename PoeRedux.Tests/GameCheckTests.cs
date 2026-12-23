using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using System.IO.Compression;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>The check of all patches on a real game before a release. The GK rules are in docs/product/requirements.md.</summary>
public class GameCheckTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", Shader = "shaders/postprocessuber.hlsl";
    private const string Vignette = "if( vignette_enable )", Blur = "if ( dof_enable )", Gray = "if( desaturation_enable )";

    private static Dictionary<string, byte[]> Files(string shader = Vignette + Blur + Gray) => new()
    {
        [A] = Text("a"),
        [B] = Text("b"),
        [Shader] = Text(shader),
        ["data/stats.datc64"] = Text("table"),
    };

    private static GameCheckReport Check(TestGame game, params IPatch[] patches) => GameCheck.Run(game.IndexPath, _ => [.. patches]);

    private static CheckedPatch Of(GameCheckReport report, string id) => report.Patches.Single(p => p.Id == id);

    // Everything on the disk: the game and the backups.
    private static Dictionary<string, string> Disk(TestGame game)
    {
        var files = Directory.GetFiles(Path.GetDirectoryName(game.IndexPath)!, "*", SearchOption.AllDirectories);
        if (Directory.Exists(BackupStore.BackupDirectory))
            files = [.. files, .. Directory.GetFiles(BackupStore.BackupDirectory, "*", SearchOption.AllDirectories)];
        return files.ToDictionary(f => f, f => BackupStore.Hash(File.ReadAllBytes(f)));
    }

    [Fact]
    public void It_names_the_switch_whose_line_is_gone() // GK-2, GK-7
    {
        using var game = new TestGame(Files(Vignette + Gray));

        var report = GameCheck.Run(game.IndexPath);

        Assert.True(Of(report, "post-process/depth_of_field").Failed);
        Assert.False(Of(report, "post-process/vignette").Failed);
        Assert.False(Of(report, "post-process/desaturation").Failed);
        Assert.Equal(["Background blur"], Of(report, "post-process").MissingParts); // what an Apply would say
        Assert.Equal(1, report.ExitCode);
        Assert.Contains("FAIL   post-process/depth_of_field: 1 file planned, 0 would change", report.Lines());
    }

    [Fact]
    public void It_counts_planned_changed_and_added_files() // GK-2
    {
        using var game = new TestGame(Files());

        var report = Check(game, new TextPatch("some", t => t == "a" ? "x" : null, A, B), new ObjectPatch("Metadata/PoeRedux/Thing", "x"),
            new UniqueNothing());

        Assert.Equal((2, 1, 0), (Of(report, "some").Planned, Of(report, "some").Changed, Of(report, "some").Added));
        Assert.Equal((0, 0, 1), (Of(report, "object").Planned, Of(report, "object").Changed, Of(report, "object").Added));
        Assert.False(Of(report, "nothing").Failed);
        Assert.Equal(0, report.ExitCode);
        Assert.Equal("All checks passed.", report.Lines().Last());
    }

    private sealed class UniqueNothing : IPatch
    {
        public string Id => "nothing";
        public string Name => Id;
        public string Description => Id;
        public bool NothingChosen => true;
        public void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan) { }
    }

    [Fact]
    public void A_patch_that_throws_does_not_stop_the_others() // GK-2
    {
        using var game = new TestGame(Files());

        var report = Check(game, new TextPatch("broken", _ => throw new InvalidDataException("new format"), A), Append("1", A));

        Assert.Equal(A + ": new format", Of(report, "broken").Error);
        Assert.Equal(1, Of(report, "append1").Changed);
        Assert.Equal(1, report.ExitCode);
    }

    [Fact]
    public void All_uniques_are_selected() // GK-2
    {
        var files = MissingUniquesTests.Files();
        files["data/stats.datc64"] = Text("table");
        using var game = new TestGame(files);

        var uniques = Of(GameCheck.Run(game.IndexPath), "unique-items");

        Assert.Null(uniques.Error);
        Assert.False(uniques.NothingChosen);
        Assert.Equal(4, uniques.Changed); // the world item, the looks and two tables of texts
    }

    [Fact]
    public void It_names_uniques_without_a_model()
    {
        var files = MissingUniquesTests.Files(magebloodModel: "Metadata/Items/Gone.ao");
        files["data/stats.datc64"] = Text("table");
        using var game = new TestGame(files);

        var uniques = Of(GameCheck.Run(game.IndexPath), "unique-items");

        Assert.False(uniques.Failed);
        Assert.Equal(["left out, because their model is not in the game: Mageblood"], uniques.Notes);
    }

    [Fact]
    public void Nothing_on_the_disk_changes() // GK-1
    {
        using var game = new TestGame(Files());
        void CheckTwice()
        {
            var before = Disk(game);
            GameCheck.Run(game.IndexPath);
            Assert.Equal(before, Disk(game));
        }

        CheckTwice();
        game.Apply(Append("1", A));
        CheckTwice();
        game.Move(); // the app would write the new path into the backup
        CheckTwice();
        game.Restore();
        CheckTwice();
        // A backup from before the list, with a broken archive: the app would rename it.
        Directory.CreateDirectory(BackupStore.BackupDirectory);
        File.WriteAllText(Path.Combine(BackupStore.BackupDirectory, "poe1.zip"), "broken");
        CheckTwice();
    }

    [Fact]
    public void The_game_may_be_running() // GK-1
    {
        using var game = new TestGame(Files());
        using var running = new FileStream(game.IndexPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.Equal(1, Of(Check(game, Append("1", A)), "append1").Changed);
    }

    [Fact]
    public void A_patched_game_gives_the_same_numbers() // GK-3
    {
        using var game = new TestGame(Files());
        IPatch[] patches = [new TextPatch("only-a", t => t == "a" ? "x" : null, A, B), new PostProcess()];
        string Numbers() => GameCheck.Run(game.IndexPath, _ => [new TextPatch("only-a", t => t == "a" ? "x" : null, A, B), new PostProcess()]).ToJson().ToJsonString();
        var clean = Numbers();

        game.Apply(patches);
        Assert.Equal(clean, Numbers());
        game.Move();
        Assert.Equal(clean, Numbers());
        game.Restore();
        Assert.Equal(clean, Numbers());
        game.Apply(Append("2", B)); // the originals of the first run are in PoE Redux's bundles now, without an entry
        Assert.Equal(clean, Numbers());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_backup_it_says_what_it_could_not_check(bool onlyOriginals) // GK-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        if (onlyOriginals)
            game.Backup!.DeleteOriginals();
        else
            Directory.Delete(BackupStore.BackupDirectory, true);

        var report = Check(game, Append("2", A), Append("3", B));

        Assert.Equal((0, 1, false), (Of(report, "append2").Changed, Of(report, "append2").Unchecked, Of(report, "append2").Failed));
        Assert.Equal((1, 0), (Of(report, "append3").Changed, Of(report, "append3").Unchecked));
        Assert.Equal(2, report.ExitCode);
        Assert.Contains("??   append2: 1 file planned, 0 would change, 1 not checked", report.Lines());
    }

    [Fact]
    public void A_damaged_original_is_not_checked() // GK-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var archive = game.Backup!.Archives.Single();
        File.Delete(archive);
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        using (var entry = zip.CreateEntry(A).Open())
            entry.Write(Text("other"));

        Assert.Equal(1, Of(Check(game, Append("2", A)), "append2").Unchecked);
    }

    [Fact]
    public void It_lists_built_in_folders_that_are_gone() // GK-4
    {
        var files = Files();
        files["metadata/effects/microtransactions/waypoint_new/x.pet"] = Text("x"); // matched by the start of the path
        files["metadata/effects/microtransactions/town_portals/x.pet"] = Text("x");
        using var game = new TestGame(files);
        var before = Check(game, new Mtx());
        Assert.Equal(["metadata/effects/microtransactions/hideout/mapdevice", "metadata/effects/microtransactions/misc/mapdevice"], before.MissingFolders);

        files.Remove("metadata/effects/microtransactions/town_portals/x.pet");
        game.Install(files);
        var lines = Check(game, new Mtx()).Lines(before.ToJson()).ToList();

        Assert.Contains("  metadata/effects/microtransactions/town_portals  (new)", lines);
        Assert.Contains("  metadata/effects/microtransactions/misc/mapdevice", lines);
    }

    [Fact]
    public void It_lists_files_that_two_patches_change() // GK-5
    {
        using var game = new TestGame(Files());

        // Planned by both is not enough: "none" changes nothing in b.
        var report = Check(game, Append("1", A, B), Append("2", A), new TextPatch("none", _ => null, B));

        Assert.Equal(["append1 + append2"], report.Overlaps.Keys);
        Assert.Equal([A], report.Overlaps["append1 + append2"]);
        Assert.Contains("    " + A, report.Lines());
    }

    [Fact]
    public void A_later_run_says_what_changed() // GK-6
    {
        using var game = new TestGame(Files());
        var saved = Check(game, Append("1", A, B)).ToJson();
        Assert.Contains("Nothing changed since the saved run.", Check(game, Append("1", A, B)).Lines(saved));

        var files = Files();
        files.Remove(B);
        game.Install(files);
        var lines = Check(game, Append("1", A, B)).Lines(saved);

        Assert.Contains("  append1: 2 files planned, 2 would change -> 1 file planned, 1 would change", lines);
        Assert.DoesNotContain(Path.GetFileName(Path.GetDirectoryName(game.IndexPath))!, saved.ToJsonString());
        Assert.DoesNotContain("poeredux-tests-", saved.ToJsonString());
    }

    [Fact]
    public void A_file_of_neither_game_is_refused()
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });

        Assert.Throws<InvalidDataException>(() => GameCheck.Run(game.IndexPath));
    }
}
