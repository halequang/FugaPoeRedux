using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.IO.Compression;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A damaged list of the backup. The BR rules are in docs/product/parts.</summary>
public class BackupRepairTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";
    private const string ObjectType = "Metadata/PoeRedux/TestMarker";

    private static Dictionary<string, byte[]> Files() => new() { [A] = Text("a"), [B] = Text("b"), [C] = Text("c") };

    private static string List => Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json");

    private static (string?, string?, string?) Texts(TestGame game) => (game.ReadText(A), game.ReadText(B), game.ReadText(C));

    private static void Break(string file) => File.WriteAllText(file, "{ \"version\": 1, \"install\": ");

    [Fact]
    public void A_save_keeps_the_list_before_it() // BR-1
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var first = File.ReadAllText(List);

        game.Apply(Append("1", A, B));

        // Each run saves the list more than once; the copy is a whole list from before the last save.
        Assert.Contains(A, File.ReadAllText(List + ".previous"));
        Assert.NotEqual(first, File.ReadAllText(List));
    }

    [Fact]
    public void A_damaged_list_uses_the_previous_one_and_every_original_comes_back() // BR-1, BR-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Apply(Append("1", A, B, C)); // B and C are only in the archive of this run, not in the previous list
        Break(List);
        var damaged = File.ReadAllText(List);

        var backup = BackupStore.Find(PoeGame.PoE1, game.IndexPath);
        Assert.Equal(BackupRepair.Previous, backup!.Repair);
        Assert.True(backup.PatchedCount > 0); // Restore is on

        var result = game.Restore();

        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.Equal(0, result.FilesDamaged);
        Assert.Equal(damaged, File.ReadAllText(List + ".damaged"));
    }

    [Fact]
    public void Two_damaged_lists_are_rebuilt_from_the_archives() // BR-2, BR-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Apply(Append("1", A, B, C));
        Break(List);
        Break(List + ".previous");

        var backup = BackupStore.Find(PoeGame.PoE1, game.IndexPath);
        Assert.Equal((BackupRepair.Rebuilt, 3), (backup!.Repair, backup.PatchedCount));

        game.Restore();

        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.True(File.Exists(List + ".damaged"));
    }

    [Fact]
    public void A_rebuilt_list_without_its_game_file_is_still_found() // BR-2
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        File.WriteAllText(List, "not json");
        Break(List + ".previous");

        var backup = BackupStore.Find(PoeGame.PoE1, game.IndexPath);
        Assert.Equal((BackupRepair.Rebuilt, null), (backup!.Repair, backup.Install));

        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));
    }

    [Fact]
    public void A_damaged_list_is_never_overwritten() // BR-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        File.WriteAllText(List, "first damage");
        _ = BackupStore.Find(PoeGame.PoE1, game.IndexPath);

        game.Apply(Append("2", A)); // a new list from the previous one
        File.WriteAllText(List, "second damage");
        _ = BackupStore.Find(PoeGame.PoE1, game.IndexPath);

        Assert.Equal("first damage", File.ReadAllText(List + ".damaged"));
        Assert.Equal("second damage", File.ReadAllText(List + ".damaged2"));
        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.True(File.Exists(List + ".damaged")); // Restore deletes the backup, not the damaged lists
    }

    [Fact]
    public void A_damaged_archive_is_counted_and_the_rest_comes_back() // BR acceptance
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Apply(Append("1", A, B)); // A in poe1.zip, B in poe1.2.zip
        Break(List);
        File.WriteAllBytes(Path.Combine(BackupStore.BackupDirectory, "poe1.zip"), "not a zip"u8.ToArray());

        var result = game.Restore();

        Assert.Equal(("a1", "b", "c"), Texts(game));
        Assert.Equal(1, result.FilesDamaged);
    }

    // Two lists that say nothing, not even which game file they are for.
    private static void BreakBoth()
    {
        Break(List);
        Break(List + ".previous");
    }

    [Fact]
    public void Files_of_an_archive_that_does_not_open_are_not_taken_for_originals() // BR-2, CO-4, CO-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Apply(new ObjectPatch(ObjectType, "one"), Append("1", A, B)); // A in poe1.zip, B in poe1.2.zip
        BreakBoth();
        var second = Path.Combine(BackupStore.BackupDirectory, "poe1.2.zip");
        File.WriteAllBytes(second, "not a zip"u8.ToArray());

        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", B)));
        game.Restore();
        Assert.Equal(("a", "b1", "c"), Texts(game));
        Assert.Equal(1, game.Backup!.LostCount); // so the window says it
        Assert.True(File.Exists(second + ".broken"));
        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", B)));

        game.Install(Files()); // as after verifying the files
        _ = game.CountReplaced();
        game.Apply(Append("2", B));
        Assert.Equal(("a", "b2", "c"), Texts(game));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_backup_that_does_not_name_its_game_is_not_used_up_by_another(bool restored) // BR-2, BI-5
    {
        using var one = new TestGame(Files());
        var folder = BackupStore.BackupDirectory;
        using var two = new TestGame(Files());
        BackupStore.BackupDirectory = folder;
        if (restored) // its originals now come from PoE Redux's bundles
        {
            two.Apply(Append("1", A));
            two.Restore();
        }
        one.Apply(Append("1", A));
        BreakBoth();

        _ = two.CountReplaced();
        two.Restore();
        two.Apply(Append("2", A));

        Assert.Equal(("a1", "a2"), (one.ReadText(A), two.ReadText(A)));
        one.Restore();
        two.Restore();
        Assert.Equal(("a", "a"), (one.ReadText(A), two.ReadText(A)));
    }

    [Fact]
    public void A_damaged_list_without_a_previous_one_stays_damaged_at_the_next_look() // BR-2, BR-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        File.Delete(List + ".previous");
        Break(List);

        for (var look = 0; look < 2; look++)
            Assert.Equal(BackupRepair.Rebuilt, BackupStore.Find(PoeGame.PoE1, game.IndexPath)!.Repair);
        game.Apply(Append("2", A));
        Assert.Equal(("a2", "b", "c"), Texts(game));
        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));
    }

    [Fact]
    public void An_archive_whose_list_could_not_be_saved_is_not_kept()
    {
        using var game = new TestGame(Files());
        var block = Directory.CreateDirectory(List + ".tmp");
        Assert.ThrowsAny<Exception>(() => game.Apply(Append("1", A)));
        block.Delete();
        Assert.Empty(Directory.GetFiles(BackupStore.BackupDirectory));
        Assert.Equal(("a", "b", "c"), Texts(game));
    }

    [Fact]
    public void An_archive_left_without_a_list_writes_nothing_into_a_restored_game() // as after a power cut in the first Apply
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var archive = Path.Combine(BackupStore.BackupDirectory, "poe1.zip");
        var old = File.ReadAllBytes(archive);
        game.Restore();
        File.WriteAllBytes(archive, old);
        var updated = Files();
        updated[A] = Text("new");
        game.Install(updated);

        game.Apply(Append("1", A));
        game.Restore();
        _ = game.CountReplaced();
        game.Restore();

        Assert.Equal(("new", "b", "c"), Texts(game));
    }

    [Fact]
    public void Added_files_that_a_rebuilt_list_lacks_are_still_known() // BR-2
    {
        using var game = new TestGame(Files());
        game.Apply(new ObjectPatch(ObjectType, "one"), Append("1", A));
        BreakBoth();
        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));

        game.Apply(new ObjectPatch(ObjectType, "two"), Append("1", A));
        Assert.Equal(("a1", "b", "c"), Texts(game));
        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));
    }

    [Fact]
    public void Restore_of_a_good_list_is_as_before()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Assert.Equal(BackupRepair.None, BackupStore.Find(PoeGame.PoE1, game.IndexPath)!.Repair);
        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.False(File.Exists(List + ".previous"));
    }

    [Fact]
    public void Archives_of_a_version_before_lists_are_read_as_before()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        File.Delete(List);
        File.Delete(List + ".previous");

        Assert.Equal(BackupRepair.None, BackupStore.Find(PoeGame.PoE1, game.IndexPath)?.Repair ?? BackupRepair.None);
    }

    // The window, with its settings and logs beside the backups, answering each question with answer.
    private static (MainWindowViewModel Window, List<string> Asked) Open(TestGame game, bool answer)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.Save();
        var asked = new List<string>();
        return (new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null) { Window = new Answers(answer, asked) }, asked);
    }

    private sealed class Answers(bool answer, List<string> asked) : IWindowServices
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel)
        {
            asked.Add(message);
            return Task.FromResult(answer);
        }
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public void Open(string pathOrUrl) { }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restore_from_a_rebuilt_list_asks_first(bool answer) // BR-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Break(List);
        Break(List + ".previous");
        var (window, asked) = Open(game, answer);
        await window.InstallCheck;
        Assert.True(window.RestoreCommand.CanExecute(null));

        await window.RestoreCommand.ExecuteAsync(null);

        Assert.Equal([MainWindowViewModel.RebuiltWarning], asked);
        Assert.Equal(answer ? ("a", "b", "c") : ("a1", "b1", "c"), Texts(game));
    }

    [Fact]
    public async Task Restore_from_the_previous_list_does_not_ask() // BR-1, BR-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Break(List);
        var (window, asked) = Open(game, answer: false);
        await window.InstallCheck;

        await window.RestoreCommand.ExecuteAsync(null);

        Assert.Empty(asked);
        Assert.Equal(("a", "b", "c"), Texts(game));
    }
}
