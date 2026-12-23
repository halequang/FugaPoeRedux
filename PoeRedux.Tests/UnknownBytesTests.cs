using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Bytes in PoE Redux's bundles that it did not write. The UB rules are in docs/product/requirements.md.</summary>
public class UnknownBytesTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";

    private static Dictionary<string, byte[]> Files() => new() { [A] = Text("a"), [B] = Text("b"), [C] = Text("c") };

    private static (string?, string?, string?) Texts(TestGame game) => (game.ReadText(A), game.ReadText(B), game.ReadText(C));

    private static string[] Archives => Directory.GetFiles(BackupStore.BackupDirectory, "*.zip");

    private static Dictionary<string, string> Backups() =>
        Directory.GetFiles(BackupStore.BackupDirectory).ToDictionary(f => f, f => BackupStore.Hash(File.ReadAllBytes(f)));

    // Other bytes in our bundles, without a word in the backup list.
    private static void Damage(TestGame game, params string[] paths) => GameIndex.Use(game.IndexPath, false, index =>
    {
        var records = paths.Select(p => index.TryGetFile(p, out var record) ? record : throw new FileNotFoundException(p)).ToList();
        ((PatchIndex)index).PrepareWrites(records);
        records.ForEach(r => r.Write("wrong"u8));
        index.Save();
        return true;
    });

    [Fact]
    public void Restore_puts_back_the_originals_and_keeps_the_backup() // UB-1, UB-3, UB-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Damage(game, B);

        var result = game.Restore();

        Assert.Equal((2, 0), (result.FilesRestored, result.FilesReplacedByGame));
        Assert.Equal([B], result.UnknownFiles!);
        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.Single(Archives);
        Assert.Equal((0, 0), (game.Backup!.PatchedCount, game.Backup.LostCount));
    }

    [Theory]
    [InlineData(A, B)] // the damaged file is patched again
    [InlineData(A)] // it would only be restored
    public void Apply_changes_nothing(params string[] selected) // UB-2
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Damage(game, B);
        var (before, backups) = (game.Snapshot(), Backups());

        var error = Assert.Throws<DamagedGameException>(() => game.Apply(Append("2", selected)));

        Assert.Equal("The game's files are damaged. Verify the game files in your launcher, then apply again.", error.Message);
        Assert.Equal([B], error.Files);
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(backups, Backups());
    }

    [Fact]
    public void Apply_works_after_a_restore() // the way on when the files cannot be verified
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Damage(game, B);
        game.Restore();

        game.Apply(Append("2", A, B));
        Assert.Equal(("a2", "b2", "c"), Texts(game));
        game.Restore();

        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.Empty(Archives);
    }

    [Theory]
    [InlineData(true)] // restored first
    [InlineData(false)]
    public void Verifying_the_files_ends_it(bool restore) // UB-5, UB-6
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Damage(game, B);
        Assert.Equal(0, game.CountReplaced());
        if (restore)
        {
            game.Restore();
            Assert.Equal(0, game.CountReplaced());
            Assert.Single(Archives); // the game still loads these files from PoE Redux's bundles
        }

        game.Install(Files());

        Assert.Equal(restore ? 0 : 2, game.CountReplaced());
        Assert.Equal(restore ? 0 : 1, Archives.Length);
        game.Apply(Append("2", A, B));
        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.Empty(Archives);
    }

    [Fact]
    public void A_damaged_original_of_a_damaged_file_is_not_written() // UB-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Damage(game, B);
        File.WriteAllBytes(Archives[0], new byte[50]);

        var result = game.Restore();

        Assert.Equal((0, 2), (result.FilesRestored, result.FilesDamaged));
        Assert.Equal(("a1", "wrong", "c"), Texts(game));
        Assert.Equal(2, game.Backup!.LostCount);
    }

    [Fact]
    public void An_original_the_game_seems_to_have_replaced_is_kept_too() // UB-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        var backup = Directory.GetFiles(BackupStore.BackupDirectory).ToDictionary(f => f, File.ReadAllBytes);
        // Now a comes from the game's own bundle, with other bytes, and b from PoE Redux's.
        game.Install(new Dictionary<string, byte[]> { [A] = Text("other"), [B] = Text("b"), [C] = Text("c") });
        game.Apply(Append("1", B));
        Damage(game, B);
        foreach (var (file, bytes) in backup)
            File.WriteAllBytes(file, bytes);

        var result = game.Restore();

        Assert.Equal((1, 1), (result.FilesRestored, result.FilesReplacedByGame));
        Assert.Equal(("other", "b", "c"), Texts(game));
        var kept = game.Backup!;
        Assert.Equal("a"u8, kept.ReadOriginal(A));
        kept.CloseArchives(); // Windows does not delete an open file
    }

    [Fact]
    public void After_a_crash_the_damage_is_found_again()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Damage(game, B);

        Assert.Throws<CrashException>(() => GameIndex.Use(game.IndexPath, false, index =>
            PatchRunner.Restore(index, BackupStore.Open(PoeGame.PoE1, game.IndexPath, index), new CrashAt(PatchStage.Saving))));

        Assert.Equal([B], game.Restore().UnknownFiles!);
        Assert.Equal(("a", "b", "c"), Texts(game));
    }

    [Fact]
    public void An_index_that_is_half_old_does_not_cost_the_backup() // the fault this feature is for
    {
        if (AsArchive)
            return; // the index is inside the archive, which this test does not take apart
        var random = new Random(1);
        var files = Enumerable.Range(0, 3000).ToDictionary(i => $"metadata/{random.Next():x}{i}.ot", i => Text("t" + i));
        var some = files.Keys.Take(1500).ToArray();
        using var game = new TestGame(files);
        game.Apply(Append("1", some));
        var old = File.ReadAllBytes(game.IndexPath);
        game.Apply(Append("22", some));
        game.MixIndex(old, from: 4000);

        Assert.Throws<DamagedGameException>(() => game.Apply(Append("3", some)));
        var result = game.Restore();

        Assert.NotEmpty(result.UnknownFiles!);
        Assert.Equal((1500, 0), (result.FilesRestored, result.FilesReplacedByGame));
        Assert.NotEmpty(Archives);
        Assert.All(files, f => Assert.Equal(f.Value, game.Read(f.Key)));
    }

    [Theory]
    [InlineData(0.02)]
    [InlineData(0.5)]
    [InlineData(0.98)]
    public void An_index_file_that_was_cut_off_does_not_cost_the_backup(double written)
    {
        if (AsArchive)
            return;
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        var half = File.ReadAllBytes(game.IndexPath);
        game.Apply(Append("22", A, B));
        var after = File.ReadAllBytes(game.IndexPath);
        Array.Copy(after, half, (int)(Math.Min(after.Length, half.Length) * written));
        File.WriteAllBytes(game.IndexPath, half);

        // The real Oodle does not open such a file, and the stand-in may.
        PatchResult? result = null;
        var error = Record.Exception(() => result = game.Restore());

        if (error is not null || result!.UnknownFiles!.Count > 0)
            Assert.NotEmpty(Archives);
        else
            Assert.Equal(("a", "b", "c"), Texts(game));
    }

    [Fact]
    public async Task The_window_and_the_log_say_it() // UB-2, UB-4, UB-7
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));
        Damage(game, B);
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.InstallCheck;

        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(("error", "The game's files are damaged. Verify the game files in your launcher, then apply again."), (window.StatusKind, window.StatusText));
        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Equal(("warning", "Restored 2 files. The game's files were damaged: verify them in your launcher. The backup is kept"), (window.StatusKind, window.StatusText));

        var logs = Directory.GetFiles(RunLog.LogDirectory).Select(File.ReadAllText).ToList();
        Assert.Equal(2, logs.Count(l => l.Contains($"unknown bytes in PoE Redux's bundles: 1 files: {B}", StringComparison.Ordinal)));
    }
}
