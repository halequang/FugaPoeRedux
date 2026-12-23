using PoeRedux.Services;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>
/// A damaged list with game updates in between: a list made from the archives must still never write an old original over
/// an update, nor take a patched file for an original. The BR rules are in docs/product/requirements.md.
/// </summary>
public class BackupRepairUpdateTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";
    private static Dictionary<string, byte[]> Files(string a = "a") => new() { [A] = Text(a), [B] = Text("b") };
    private static string[] Lists() => Directory.GetFiles(BackupStore.BackupDirectory, "*.backup.json*");
    private static void DamageLists() { foreach (var l in Lists()) File.WriteAllText(l, "{ damaged"); }

    [Fact]
    public void Without_damage_the_update_is_kept()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files("new"));
        game.Apply(Append("1", A));
        game.Restore();
        Assert.Equal("new", game.ReadText(A));
    }

    [Fact]
    public void Apply_after_both_lists_are_damaged_starts_from_the_original()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        DamageLists();
        game.Apply(Append("2", A));
        Assert.Equal("a2", game.ReadText(A));
    }

    [Fact]
    public void Restore_after_an_update_gives_the_new_original()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        game.Install(new Dictionary<string, byte[]> { [A] = Text("new"), [B] = Text("b") });
        game.Apply(Append("1", A));
        // B keeps the first archive in use
        var archives = Directory.GetFiles(BackupStore.BackupDirectory, "*.zip").Length;
        DamageLists();
        game.Restore();
        Assert.Equal(("new", "b", archives), (game.ReadText(A), game.ReadText(B), archives));
    }

    [Fact]
    public void A_file_the_game_replaced_does_not_get_its_old_original()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files("new"));
        DamageLists();
        game.Restore();
        Assert.Equal("new", game.ReadText(A));
    }

    [Fact]
    public void Apply_does_not_take_patched_files_for_originals_when_an_archive_is_damaged_too()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        DamageLists();
        File.WriteAllText(Path.Combine(BackupStore.BackupDirectory, "poe1.zip"), "damaged");
        try { game.Apply(Append("2", A)); } catch (Exception e) when (e is not Xunit.Sdk.XunitException) { }
        Assert.NotEqual("a12", game.ReadText(A));
    }

    [Fact]
    public void Delete_backup_before_any_run_still_guards_the_patched_files() // BR-2, with LB
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        DamageLists();
        BackupStore.Find(Models.PoeGame.PoE1, game.IndexPath)!.DeleteOriginals();

        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));
        Assert.Equal("a1", game.ReadText(A));
    }
}
