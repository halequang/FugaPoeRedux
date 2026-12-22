using PoeRedux.Models;
using PoeRedux.Services;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Several installs of one game on a PC. The BI rules are in docs/product/requirements.md.</summary>
public class InstallTests
{
    private const string A = "metadata/a.ot";

    private static Dictionary<string, byte[]> Files(string a = "a") => new() { [A] = Text(a), ["metadata/b.ot"] = Text("b") };

    private static string RootManifest => Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json");

    // Versions up to 1.2.4 did not write whose backup it is.
    private static void MakeUnclaimed()
    {
        var manifest = JsonNode.Parse(File.ReadAllText(RootManifest))!.AsObject();
        Assert.True(manifest.Remove("install"));
        File.WriteAllText(RootManifest, manifest.ToJsonString());
    }

    [Fact]
    public void Restoring_one_install_leaves_the_other_restorable() // BI-2, BI-5
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        two.Apply(Append("2", A));

        two.Restore();
        Assert.Equal(("a1", "a"), (one.ReadText(A), two.ReadText(A)));
        Assert.Null(two.Backup);

        Assert.Equal(1, one.Restore().FilesRestored);
        Assert.Equal("a", one.ReadText(A));
        Assert.Empty(Directory.GetFileSystemEntries(BackupStore.BackupDirectory));
    }

    [Fact]
    public void Restoring_an_unpatched_install_keeps_the_backup_of_the_other() // BI-5
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));

        two.Restore();

        one.Restore();
        Assert.Equal("a", one.ReadText(A));
    }

    [Fact]
    public void Different_settings_on_two_installs_do_not_stack() // BI-2
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        two.Apply(Append("2", A));
        two.Apply(Append("3", A));
        one.Apply(Append("4", A));
        Assert.Equal(("a4", "a3"), (one.ReadText(A), two.ReadText(A)));

        one.Restore();
        two.Restore();
        Assert.Equal(("a", "a"), (one.ReadText(A), two.ReadText(A)));
    }

    [Fact]
    public void An_unpatched_second_install_shows_no_backup_and_no_notice() // BI-2
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));

        Assert.Null(two.Backup);
        Assert.Equal(0, two.CountReplaced());
        Assert.Equal(1, one.Backup!.PatchedCount);
    }

    [Fact]
    public void Case_and_slash_direction_do_not_matter() // BI-1
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));

        Assert.NotNull(BackupStore.Find(PoeGame.PoE1, game.IndexPath.ToUpperInvariant()));
        // The other slash everywhere but in the root, which has to stay one that this system knows.
        var root = Path.GetPathRoot(game.IndexPath)!;
        var (from, to) = OperatingSystem.IsWindows() ? ('\\', '/') : ('/', '\\');
        Assert.NotNull(BackupStore.Find(PoeGame.PoE1, root + game.IndexPath[root.Length..].Replace(from, to)));
        Assert.Null(BackupStore.Find(PoeGame.PoE1, game.IndexPath + "2"));
    }

    [Theory]
    [InlineData(true)] // the window claims it when the game file is chosen
    [InlineData(false)] // Restore or Apply comes first
    public void A_backup_from_1_2_4_goes_to_the_install_it_patched(bool checkFirst) // BI-3
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        MakeUnclaimed();

        Assert.True(BackupStore.HasUnclaimed(PoeGame.PoE1));
        Assert.Equal(0, two.CountReplaced());
        Assert.Null(two.Backup);
        if (checkFirst)
        {
            Assert.Equal(0, one.CountReplaced());
            Assert.Equal(1, one.Backup!.PatchedCount);
            Assert.False(BackupStore.HasUnclaimed(PoeGame.PoE1));
        }

        one.Restore();
        Assert.Equal("a", one.ReadText(A));
    }

    [Fact]
    public void Archives_without_a_list_go_to_the_install_they_patched() // BI-3, versions before the list existed
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        File.Delete(RootManifest);

        two.Apply(Append("2", A));
        two.Restore();
        one.Restore();

        Assert.Equal(("a", "a"), (one.ReadText(A), two.ReadText(A)));
    }

    [Fact]
    public void A_backup_nobody_claims_is_kept() // BI-3, BI-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        MakeUnclaimed();
        var before = File.ReadAllText(RootManifest);
        game.Install(Files("new a"));

        game.Apply(Append("2", A));
        game.Restore();

        Assert.Equal("new a", game.ReadText(A));
        Assert.Equal(before, File.ReadAllText(RootManifest));
    }

    [Fact]
    public void A_moved_game_keeps_its_backup() // BI-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Move();
        Assert.Null(game.Backup);

        game.Apply(Append("2", A));
        Assert.Equal("a2", game.ReadText(A));
        Assert.NotNull(game.Backup);

        game.Restore();
        Assert.Equal("a", game.ReadText(A));
        Assert.False(File.Exists(RootManifest));
    }

    [Fact]
    public void A_copy_of_a_patched_game_is_not_patched_over() // its originals are not here
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        two.CopyFrom(one);
        var before = two.Snapshot();

        var error = Assert.Throws<InvalidOperationException>(() => two.Apply(Append("2", A)));

        Assert.Contains(one.IndexPath, error.Message);
        Assert.Equal(before, two.Snapshot());
        one.Restore();
        Assert.Equal("a", one.ReadText(A));
    }

    [Fact]
    public void A_restored_install_can_be_patched_again_beside_a_patched_one()
    {
        using var one = new TestGame(Files());
        using var two = Beside(one, Files());
        one.Apply(Append("1", A));
        two.Apply(Append("1", A));
        two.Restore(); // its originals now come from PoE Redux's bundle

        two.Apply(Append("2", A));
        two.Restore();

        Assert.Equal(("a1", "a"), (one.ReadText(A), two.ReadText(A)));
    }
}
