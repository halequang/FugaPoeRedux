using PoeRedux.Models;
using PoeRedux.Services;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Patched files whose originals are gone. The LB rules are in docs/product/requirements.md.</summary>
public class LostBackupTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    private static Dictionary<string, byte[]> Files(string a = "a") => new() { [A] = Text(a), [B] = Text("b") };

    private static string[] Archives => Directory.GetFiles(BackupStore.BackupDirectory, "*.zip");

    [Fact]
    public void Apply_after_deleting_the_backup_changes_nothing() // LB-1, LB-2, LB-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Backup!.DeleteOriginals();
        var before = game.Snapshot();

        Assert.Empty(Archives);
        Assert.Equal((0, 2), (game.Backup!.PatchedCount, game.Backup.LostCount));
        for (var i = 0; i < 2; i++) // trying again does not get past it
        {
            var error = Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));
            Assert.Equal("2 files are still patched and have no backup. Verify the game files in your launcher, then apply again.", error.Message);
        }
        Assert.Equal(before, game.Snapshot());
    }

    [Theory]
    [InlineData(true)] // the window looks at the game first
    [InlineData(false)]
    public void Apply_works_once_the_game_files_are_verified(bool checkFirst) // LB-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A), new ObjectPatch("Metadata/PoeRedux/TestMarker", "object"));
        game.Backup!.DeleteOriginals();
        game.Install(Files());
        if (checkFirst)
        {
            Assert.Equal(0, game.CountReplaced());
            Assert.Null(game.Backup);
        }

        Assert.Equal(1, game.Apply(Append("2", A)).FilesBackedUp);
        Assert.Equal("a2", game.ReadText(A));
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
        Assert.Null(game.Backup);
    }

    [Fact]
    public void Looking_at_a_still_patched_game_keeps_the_guard() // LB-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Backup!.DeleteOriginals();

        Assert.Equal(0, game.CountReplaced());

        Assert.Equal(1, game.Backup!.LostCount);
        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));
    }

    [Fact]
    public void A_restored_install_can_be_patched() // its originals are in PoE Redux's bundles too
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Restore();

        game.Apply(Append("2", A));

        Assert.Equal("a2", game.ReadText(A));
    }

    [Fact]
    public void A_file_that_got_its_original_back_does_not_count() // LB-2
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Apply(Append("1", A)); // b is restored
        game.Backup!.DeleteOriginals();

        Assert.Equal(1, game.Backup!.LostCount);
        Assert.StartsWith("1 file is still patched and has no backup.", Assert.Throws<LostBackupException>(() => game.Apply(Append("2", B))).Message);
    }

    [Fact]
    public void An_archive_deleted_by_hand_is_noticed() // the same loss without the button
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Apply(Append("1", A, B)); // b's original is in the second archive
        File.Delete(Path.Combine(BackupStore.BackupDirectory, "poe1.2.zip"));

        Assert.Equal((1, 1), (game.Backup!.PatchedCount, game.Backup.LostCount));
        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));

        Assert.Equal(1, game.Restore().FilesRestored);
        Assert.Equal(("a", "b1"), (game.ReadText(A), game.ReadText(B)));
        Assert.Equal((0, 1), (game.Backup!.PatchedCount, game.Backup.LostCount));
        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));
    }

    [Fact]
    public void Added_objects_stay_while_a_patched_file_may_use_them()
    {
        const string added = "metadata/poeredux/testmarker.ot";
        using var game = new TestGame(Files());
        game.Apply(Append("1", A), new ObjectPatch("Metadata/PoeRedux/TestMarker", "object"));
        game.Backup!.DeleteOriginals();

        Assert.Equal((0, 1), (game.Backup!.PatchedCount, game.Backup.LostCount));
        game.Restore();

        Assert.NotNull(game.Read(added));
        Assert.Equal(1, game.Backup!.LostCount);
    }

    [Fact]
    public void Restore_leaves_nothing_behind_for_a_file_the_game_removed()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(new Dictionary<string, byte[]> { [B] = Text("b") });

        game.Restore();

        Assert.Empty(Directory.GetFileSystemEntries(BackupStore.BackupDirectory));
    }

    [Fact]
    public void Only_the_list_is_left() // LB-1, to free the space
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        File.WriteAllText(Path.Combine(BackupStore.BackupDirectory, "poe1.7.zip.broken"), "");

        game.Backup!.DeleteOriginals();

        Assert.Equal(["poe1.backup.json"], Directory.GetFileSystemEntries(BackupStore.BackupDirectory).Select(f => Path.GetFileName(f)));
    }

    [Fact]
    public void A_moved_game_is_still_guarded()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Backup!.DeleteOriginals();
        game.Move();

        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));
        Assert.Equal("a1", game.ReadText(A));
    }

    [Fact]
    public void A_copy_is_not_sent_to_originals_that_are_gone()
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        one.Backup!.DeleteOriginals();
        two.CopyFrom(one);

        var error = Assert.Throws<LostBackupException>(() => two.Apply(Append("2", A)));

        Assert.DoesNotContain(one.IndexPath, error.Message);
        Assert.Equal("a1", two.ReadText(A));
    }

    [Fact]
    public void Deleting_one_backup_leaves_the_other_install_alone()
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        two.Apply(Append("2", A));

        one.Backup!.DeleteOriginals();

        two.Restore();
        Assert.Equal("a", two.ReadText(A));
        Assert.Throws<LostBackupException>(() => one.Apply(Append("3", A)));
    }

    [Fact]
    public void A_backup_without_hashes_is_guarded_by_its_bundle() // from before the list existed
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        File.Delete(Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json"));
        File.Delete(Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json.previous")); // as old versions left it
        game.CountReplaced(); // takes the archives over
        Assert.True(game.Backup!.Find(A)!.Legacy);
        game.Backup.DeleteOriginals();

        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));
        game.Install(Files());
        game.Apply(Append("2", A));
        Assert.Equal("a2", game.ReadText(A));
    }
}
