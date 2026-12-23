using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.IO.Compression;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Originals that changed in the backup, as on a failing drive. The CO rules are in docs/product/requirements.md.</summary>
public class DamagedBackupTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";

    private static Dictionary<string, byte[]> Files() => new() { [A] = Text("a"), [B] = Text("b"), [C] = Text("c") };

    private static string Archive(string name = "poe1.zip") => Path.Combine(BackupStore.BackupDirectory, name);

    private static (string?, string?, string?) Texts(TestGame game) => (game.ReadText(A), game.ReadText(B), game.ReadText(C));

    // A valid archive with other bytes: nothing but the hash tells.
    private static void Damage(string zipPath, params string[] paths)
    {
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Update);
        foreach (var path in paths)
        {
            zip.GetEntry(path)!.Delete();
            using var stream = zip.CreateEntry(path).Open();
            stream.Write("wrong"u8);
        }
    }

    [Fact]
    public void Restore_puts_back_the_good_ones_and_says_which_are_not() // CO-1, CO-3, CO-4, CO-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B, C));
        Damage(Archive(), B);

        var result = game.Restore();

        Assert.Equal((2, 1), (result.FilesRestored, result.FilesDamaged));
        Assert.Equal(("a", "b1", "c"), Texts(game));
        Assert.Equal((0, 1), (game.Backup!.PatchedCount, game.Backup.LostCount));
        Assert.True(File.Exists(Archive() + ".broken"));
        Assert.False(File.Exists(Archive()));
        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));
        Assert.Equal(("a", "b1", "c"), Texts(game));
    }

    [Fact]
    public void After_verifying_the_files_everything_works_again() // CO-4
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B, C));
        Damage(Archive(), B);
        game.Restore();

        game.Install(Files());
        game.Apply(Append("2", A, B));
        Assert.Equal(("a2", "b2", "c"), Texts(game));
        Assert.Equal(0, game.Restore().FilesDamaged);

        Assert.Equal(("a", "b", "c"), Texts(game));
        Assert.Empty(Directory.GetFileSystemEntries(BackupStore.BackupDirectory)); // the .broken archive too
    }

    [Theory]
    [InlineData(A, B, C)] // the damaged files are patched again
    [InlineData(A)] // they would only be restored
    public void Apply_changes_nothing(params string[] selected) // CO-2
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B, C));
        Damage(Archive(), B, C);
        var before = game.Snapshot();

        var error = Assert.Throws<DamagedBackupException>(() => game.Apply(Append("2", selected)));

        Assert.Equal("2 originals in the backup are damaged. Click Restore original, then verify the game files in your launcher.", error.Message);
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(3, game.Backup!.PatchedCount);
        Assert.Equal(1, game.Restore().FilesRestored);
        Assert.Equal(("a", "b1", "c1"), Texts(game));
    }

    [Fact]
    public void Apply_counts_all_when_a_patch_reads_a_damaged_original_itself() // CO-2, as Unique Items does
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B, C));
        Damage(Archive(), B, C);

        Assert.StartsWith("2 originals", Assert.Throws<DamagedBackupException>(() => game.Apply(new ReadingPatch(B))).Message);
    }

    [Theory]
    [InlineData(0)] // empty
    [InlineData(40)] // cut off
    public void An_archive_that_does_not_open_damages_only_its_own_files(int length) // CO-3, CO-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Apply(Append("1", A, B, C)); // b and c are in the second archive
        var second = Archive("poe1.2.zip");
        File.WriteAllBytes(second, File.ReadAllBytes(second)[..length]);

        Assert.StartsWith("2 originals", Assert.Throws<DamagedBackupException>(() => game.Apply(Append("2", A))).Message);
        var result = game.Restore();

        Assert.Equal((1, 2), (result.FilesRestored, result.FilesDamaged));
        Assert.Equal(("a", "b1", "c1"), Texts(game));
        Assert.True(File.Exists(second + ".broken"));
        Assert.False(File.Exists(Archive())); // all of it was put back
    }

    [Fact]
    public void Added_objects_stay_while_a_damaged_file_may_use_them()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B), new ObjectPatch("Metadata/PoeRedux/TestMarker", "object"));
        Damage(Archive(), B);

        game.Restore();

        Assert.NotNull(game.Read("metadata/poeredux/testmarker.ot"));
    }

    [Fact]
    public void After_a_crash_the_damage_is_found_again()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B, C));
        Damage(Archive(), B);

        Assert.Throws<CrashException>(() => GameIndex.Use(game.IndexPath, false, index =>
            PatchRunner.Restore(index, BackupStore.Open(PoeGame.PoE1, game.IndexPath, index), new CrashAt(PatchStage.Saving))));
        Assert.Equal(("a1", "b1", "c1"), Texts(game));
        Assert.Equal(1, game.Restore().FilesDamaged);

        Assert.Equal(("a", "b1", "c"), Texts(game));
        Assert.Equal(1, game.Backup!.LostCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_new_backup_that_cannot_be_read_back_stops_the_apply(bool opens) // CO-6
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var before = game.Snapshot();
        BackupSession.Written = path =>
        {
            if (opens)
                Damage(path, C);
            else
                File.WriteAllBytes(path, new byte[100]);
        };
        try
        {
            Assert.StartsWith("The new backup could not be read back", Assert.Throws<InvalidDataException>(() => game.Apply(Append("2", A, B, C))).Message);
        }
        finally { BackupSession.Written = null; }

        Assert.Equal(before, game.Snapshot());
        Assert.Equal(1, game.Backup!.PatchedCount);
        Assert.Equal(["poe1.backup.json", "poe1.backup.json.previous", "poe1.patched-by.json", "poe1.zip"], Directory.GetFiles(BackupStore.BackupDirectory).Select(f => Path.GetFileName(f)).Order());
        game.Apply(Append("2", A, B, C));
        game.Restore();
        Assert.Equal(("a", "b", "c"), Texts(game));
    }

    [Fact]
    public void An_archive_in_use_is_not_taken_for_damaged()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));

        using (new FileStream(Archive(), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => game.Restore());

        Assert.Equal(0, game.Restore().FilesDamaged);
        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public async Task The_window_says_it() // CO-2, CO-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B, C));
        Damage(Archive(), B);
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
        Assert.Equal(("error", "1 original in the backup is damaged. Click Restore original, then verify the game files in your launcher."), (window.StatusKind, window.StatusText));

        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Equal(("warning", "Restored 2 files. 1 file still patched because the backup is damaged: verify the game files in your launcher"), (window.StatusKind, window.StatusText));
    }

    // Reads an original while it collects its files.
    private sealed class ReadingPatch(string path) : Patches.IPatch
    {
        public string Id => "reading";
        public string Name => Id;
        public string Description => Id;

        public void Collect(LibBundle3.Nodes.DirectoryNode root, Patches.PatchPlan plan) =>
            plan.ReadOriginal(Helpers.GameTree.FindFile(root, path)!.Record);
    }
}
