using PoeRedux.Patches;
using PoeRedux.Services;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

public class PatchRunnerTests
{
    private const string A = "metadata/a.ot";
    private const string B = "metadata/b.ot";
    private const string C = "shaders/c.hlsl";
    private const string ObjectType = "Metadata/PoeRedux/TestMarker";
    private const string ObjectPath = "metadata/poeredux/testmarker.ot";

    private static Dictionary<string, byte[]>[] Files(string a = "a", string b = "b", string c = "c") =>
        [new() { [A] = Text(a), [B] = Text(b) }, new() { [C] = Text(c) }];

    private static void AssertFiles(TestGame game, string a, string b, string c) =>
        Assert.Equal((a, b, c), (game.ReadText(A), game.ReadText(B), game.ReadText(C)));

    [Fact]
    public void After_a_failed_save_an_unchanged_file_is_still_known()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(PatchStage.Saving), Append("2", A)));
        game.Apply(Append("1", A), Append("1", B)); // A holds "a1" already
        game.Apply(Append("3", A));
        Assert.Equal("a3", game.ReadText(A));
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public void However_many_saves_fail_what_the_game_holds_is_still_known()
    {
        using var game = new TestGame(Files());
        game.Apply(new ObjectPatch(ObjectType, "1"), Append("1", A));
        foreach (var text in new[] { "2", "3", "4" })
            Assert.Throws<CrashException>(() => game.Apply(new CrashAt(PatchStage.Saving), new ObjectPatch(ObjectType, text), Append(text, A)));
        game.Apply(new ObjectPatch(ObjectType, "5"), Append("5", A));
        Assert.Equal("a5", game.ReadText(A));
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public void Apply_changes_only_the_targeted_files()
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();

        var result = game.Apply(Append("1", A, C));

        AssertFiles(game, "a1", "b", "c1");
        Assert.Equal((2, 2, 0, 2, 0), (result.FilesChecked, result.FilesWritten, result.FilesRestored, result.FilesBackedUp, result.FilesReplacedByGame));
        Assert.Empty(result.PatchesThatFoundNothing);
        // The game's own bundles stay as they were: only the index changes, and one bundle is added.
        var after = game.Snapshot();
        Assert.All(before.Where(f => f.Key != "_.index.bin"), f => Assert.Equal(f.Value, after[f.Key]));
        Assert.Single(game.OurBundles);
    }

    [Fact]
    public void Applying_again_writes_nothing()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var before = game.Snapshot();

        var result = game.Apply(Append("1", A));

        Assert.Equal(0, result.FilesWritten);
        Assert.Empty(result.PatchesThatFoundNothing);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_changed_setting_starts_from_the_original()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));

        game.Apply(Append("2", A));

        AssertFiles(game, "a2", "b", "c");
    }

    [Fact]
    public void A_patch_turned_off_gets_its_files_back()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A), Append("2", C));

        var result = game.Apply(Append("1", A));

        AssertFiles(game, "a1", "b", "c");
        Assert.Equal(1, result.FilesRestored);
    }

    [Fact]
    public void Patches_on_one_file_run_in_order()
    {
        using var game = new TestGame(Files());

        game.Apply(Append("1", A), Append("2", A));

        AssertFiles(game, "a12", "b", "c");
    }

    [Fact]
    public void Restore_brings_back_every_original_and_deletes_the_backup()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Apply(Append("2", B, C));

        var result = game.Restore();

        AssertFiles(game, "a", "b", "c");
        Assert.Equal(2, result.FilesRestored);
        Assert.Null(game.Backup);
    }

    [Fact]
    public void A_patch_that_changes_nothing_is_reported()
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();
        IPatch noMatch = new TextPatch("no-match", _ => null, A);
        IPatch sameText = new TextPatch("same-text", text => text, A);
        IPatch noFile = Append("1", "metadata/missing.ot");

        var result = game.Apply(noMatch, sameText, noFile);

        Assert.Equal([noMatch, sameText, noFile], result.PatchesThatFoundNothing);
        Assert.Equal(before, game.Snapshot());
        Assert.Null(game.Backup);
    }

    [Fact]
    public void Restore_leaves_a_file_the_game_updated()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Install(Files(a: "new a", b: "new b"));

        var result = game.Restore();

        AssertFiles(game, "new a", "new b", "c");
        Assert.Equal((0, 2), (result.FilesRestored, result.FilesReplacedByGame));
    }

    [Fact]
    public void Apply_after_an_update_patches_and_backs_up_the_new_version()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files(a: "new a"));

        var result = game.Apply(Append("1", A));
        AssertFiles(game, "new a1", "b", "c");
        Assert.Equal((1, 1), (result.FilesBackedUp, result.FilesReplacedByGame));

        game.Restore();
        AssertFiles(game, "new a", "b", "c");
    }

    [Fact]
    public void Originals_left_by_a_crash_are_not_taken_for_a_game_update()
    {
        using var game = new TestGame(Files());
        // The backup list already says the file is patched, but the index was not saved.
        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(PatchStage.Saving), Append("1", A)));

        var result = game.Apply(Append("1", A));

        Assert.Equal((1, 0, 0), (result.FilesWritten, result.FilesBackedUp, result.FilesReplacedByGame));
        game.Restore();
        AssertFiles(game, "a", "b", "c");
    }

    [Fact]
    public void Originals_put_back_by_the_launcher_are_not_taken_for_a_game_update()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Install(Files()); // as Verify integrity of game files does

        var result = game.Apply(Append("1", A));

        AssertFiles(game, "a1", "b", "c");
        Assert.Equal(0, result.FilesReplacedByGame);
        // B holds its original and no patch targets it, so it no longer counts as patched.
        Assert.Equal(1, game.Backup!.PatchedCount);
        game.Restore();
        AssertFiles(game, "a", "b", "c");
    }

    [Fact]
    public void A_transform_that_throws_leaves_the_game_untouched()
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();

        Assert.Throws<CrashException>(() => game.Apply(Append("1", A), new TextPatch("throws", _ => throw new CrashException(), C)));

        Assert.Equal(before, game.Snapshot());
        Assert.Null(game.Backup);
    }

    [Theory]
    [InlineData(PatchStage.Writing)]
    [InlineData(PatchStage.Saving)]
    public void A_crash_in_the_first_apply_leaves_the_game_playable_and_restorable(PatchStage stage)
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();

        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(stage), Append("1", A)));
        Assert.Equal(before, game.Snapshot());

        game.Apply(Append("1", A));
        AssertFiles(game, "a1", "b", "c");
        game.Restore();
        AssertFiles(game, "a", "b", "c");
    }

    [Theory]
    [InlineData(PatchStage.Writing)]
    [InlineData(PatchStage.Saving)]
    public void A_crash_in_a_later_apply_does_not_lose_the_originals(PatchStage stage)
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));

        // The index still points to the first apply, while the backup list may already know the second.
        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(stage), Append("2", A, C)));
        AssertFiles(game, "a1", "b", "c");

        game.Restore();
        AssertFiles(game, "a", "b", "c");
    }

    [Fact]
    public void A_crash_right_after_the_index_is_saved_does_not_lose_the_originals()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));

        // A folder where the backup list is written first makes the save after the index fail.
        var blocker = Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json.tmp");
        Assert.ThrowsAny<Exception>(() => game.Apply(new RunAt(PatchStage.Saving, () => Directory.CreateDirectory(blocker)), Append("2", A)));
        Directory.Delete(blocker);
        AssertFiles(game, "a2", "b", "c");

        game.Restore();
        AssertFiles(game, "a", "b", "c");
    }

    [Fact]
    public void A_crash_while_turning_a_patch_off_can_be_repeated()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A), Append("2", C));

        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(PatchStage.Saving), Append("1", A)));
        AssertFiles(game, "a1", "b", "c2");

        game.Apply(Append("1", A));
        AssertFiles(game, "a1", "b", "c");
    }

    [Fact]
    public void An_added_object_goes_away_when_its_patch_is_off()
    {
        using var game = new TestGame(Files());

        game.Apply(new ObjectPatch(ObjectType, "one"), Append("1", A));
        Assert.Equal("one", game.ReadText(ObjectPath));
        game.Apply(new ObjectPatch(ObjectType, "two"), Append("1", A));
        Assert.Equal("two", game.ReadText(ObjectPath));

        game.Apply(Append("1", A));
        Assert.Null(game.Read(ObjectPath));
        AssertFiles(game, "a1", "b", "c");
    }

    [Fact]
    public void Restore_removes_added_objects()
    {
        using var game = new TestGame(Files());
        game.Apply(new ObjectPatch(ObjectType, "one"), Append("1", A));

        game.Restore();

        Assert.Null(game.Read(ObjectPath));
        AssertFiles(game, "a", "b", "c");
        // The originals are written to PoE Redux's bundle, never back into the game's, so one stays.
        Assert.Single(game.OurBundles);
    }

    [Fact]
    public void An_object_never_replaces_a_file_of_the_game()
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [ObjectPath] = Text("the game's") });
        var before = game.Snapshot();

        Assert.Throws<InvalidDataException>(() => game.Apply(new ObjectPatch(ObjectType, "ours")));

        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Repeated_applies_do_not_pile_up_bundles()
    {
        using var game = new TestGame(Files());

        for (var i = 0; i < 5; i++)
        {
            game.Apply(Append(i.ToString(), A, C));
            AssertFiles(game, "a" + i, "b", "c" + i);
            Assert.Single(game.OurBundles);
        }

        // Survivors move along when the bundle they share with a changed file is rebuilt.
        game.Apply(Append("4", A), Append("5", C));
        AssertFiles(game, "a4", "b", "c5");
        Assert.Single(game.OurBundles);
    }

    [Fact]
    public void Files_across_chunks_and_read_ranges_keep_their_bytes()
    {
        // Sizes around the 256 KB chunk, a gap of unpatched files, and more than one 8 MB read range.
        var random = new Random(1);
        int[] sizes = [0, 1, 256 * 1024 - 2, 256 * 1024, 256 * 1024 + 1, 700_000, 5_000_000, 5_000_000, 3];
        var files = new Dictionary<string, byte[]>();
        for (var i = 0; i < sizes.Length; i++)
        {
            files[$"data/{i}.bin"] = new byte[sizes[i]];
            files[$"data/{i}.gap"] = new byte[300_000];
            random.NextBytes(files[$"data/{i}.bin"]);
        }
        using var game = new TestGame(files);

        game.Apply(new ReverseBinaries());

        foreach (var (path, original) in files)
            Assert.True(game.Read(path).AsSpan().SequenceEqual(path.EndsWith(".bin") ? original.Reverse().ToArray() : original), path);

        game.Restore();
        foreach (var (path, original) in files)
            Assert.True(game.Read(path).AsSpan().SequenceEqual(original), path);
    }

    private sealed class ReverseBinaries : IPatch
    {
        public string Id => "reverse";
        public string Name => Id;
        public string Description => Id;

        public void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan)
        {
            foreach (var file in Helpers.GameTree.FindFiles(root, ".bin"))
                plan.Add(file, bytes => bytes.Reverse().ToArray());
        }
    }
}
