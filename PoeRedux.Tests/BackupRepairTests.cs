using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.IO.Compression;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A damaged list of the backup. The BR rules are in docs/product/requirements.md.</summary>
public class BackupRepairTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";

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
