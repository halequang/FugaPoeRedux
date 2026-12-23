using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.IO.Compression;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Whether the backup is whole, before it is needed. The BC rules are in docs/product/requirements.md.</summary>
public class BackupCheckTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";

    private static string InBackup(string name) => Path.Combine(BackupStore.BackupDirectory, name);

    // The backup folder by name and content.
    private static Dictionary<string, string> Folder() => Directory.GetFiles(BackupStore.BackupDirectory)
        .ToDictionary(f => Path.GetFileName(f), f => BackupStore.Hash(File.ReadAllBytes(f)));

    /// <summary>A is in the first archive, B and C are in the second.</summary>
    private static TestGame TwoArchives()
    {
        var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b"), [C] = Text("c") });
        game.Apply(Append("1", A));
        game.Apply(Append("1", A, B, C));
        Assert.True(File.Exists(InBackup("poe1.2.zip")));
        return game;
    }

    private static async Task<MainWindowViewModel> Open(TestGame game)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.InstallCheck;
        return window;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // there, but without a byte
    public async Task A_missing_archive_is_told_when_the_app_opens(bool gone) // BC-1, BC-2, BC-3
    {
        using var game = TwoArchives();
        if (gone)
            File.Delete(InBackup("poe1.2.zip"));
        else
            File.WriteAllBytes(InBackup("poe1.2.zip"), []);
        var before = Folder();

        var window = await Open(game);

        Assert.Equal(("warning", "Part of the backup is missing: 2 files cannot be restored. Verify the game files in your launcher."),
            (window.StatusKind, window.StatusText));
        Assert.Equal(before, Folder());
    }

    [Fact]
    public void An_archive_that_comes_back_works_again() // BC-3
    {
        using var game = TwoArchives();
        var away = File.ReadAllBytes(InBackup("poe1.2.zip"));
        File.Delete(InBackup("poe1.2.zip"));
        // A save meanwhile, as after a move of the game, keeps the name.
        game.Backup!.Save();
        Assert.Equal((1, 2), (game.Backup!.PatchedCount, game.Backup.LostCount));
        Assert.Throws<LostBackupException>(() => game.Apply(Append("2", A)));

        // Even after a Restore of what is left.
        game.Restore();
        Assert.Equal(("a", "b1", "c1"), (game.ReadText(A), game.ReadText(B), game.ReadText(C)));
        File.WriteAllBytes(InBackup("poe1.2.zip"), away);

        Assert.Equal((2, 0, 0), (game.Backup!.PatchedCount, game.Backup.LostCount, game.Backup.MissingCount));
        game.Restore();
        Assert.Equal(("a", "b", "c"), (game.ReadText(A), game.ReadText(B), game.ReadText(C)));
        Assert.Empty(Directory.GetFiles(BackupStore.BackupDirectory));
    }

    [Fact]
    public void A_deleted_backup_is_not_a_missing_one()
    {
        using var game = TwoArchives();
        File.Delete(InBackup("poe1.2.zip"));
        game.Backup!.DeleteOriginals();
        Assert.Equal((0, 3, 0), (game.Backup!.PatchedCount, game.Backup.LostCount, game.Backup.MissingCount));
    }

    [Fact]
    public async Task A_whole_backup_is_good() // BC-4, BC-5
    {
        using var game = TwoArchives();
        var window = await Open(game);
        var before = Folder();

        await window.CheckBackupCommand.ExecuteAsync(null);

        Assert.Equal(("success", "All 3 originals are good", false), (window.StatusKind, window.StatusText, window.IsBusy));
        Assert.Equal(before, Folder());
        game.Restore(); // the check left nothing open
        Assert.Equal("a", game.ReadText(A));
    }

    [Fact]
    public async Task A_changed_byte_and_a_missing_archive_are_told_apart() // BC-5
    {
        using var game = TwoArchives();
        using (var zip = ZipFile.Open(InBackup("poe1.2.zip"), ZipArchiveMode.Update))
        {
            zip.GetEntry(B)!.Delete();
            using var stream = zip.CreateEntry(B).Open();
            stream.Write("x"u8);
        }
        File.Delete(InBackup("poe1.zip"));
        var before = Folder();
        var snapshot = game.Snapshot();
        var window = await Open(game);

        await window.CheckBackupCommand.ExecuteAsync(null);

        Assert.Equal("Checked 3 originals. 2 things to look at.", window.Notice!.Short);
        Assert.Equal("1 of 3 originals are good. 1 original missing. 1 original damaged. Click Restore original to put the others back, "
            + "then verify the game files in your launcher", window.StatusText);
        var log = File.ReadAllText(Directory.GetFiles(RunLog.LogDirectory, "* check *").Single());
        Assert.Contains("missing: " + A, log);
        Assert.Contains("damaged: " + B, log);
        Assert.Equal(before, Folder());
        Assert.Equal(snapshot, game.Snapshot());
    }

    [Fact]
    public void Originals_without_a_hash_are_never_good() // BC-6
    {
        using var game = TwoArchives();
        foreach (var list in Directory.GetFiles(BackupStore.BackupDirectory, "poe1.backup.json*"))
            File.Delete(list); // archives of a version from before there was a list

        // Such a backup names no game file, so it is opened as Apply opens it.
        var check = GameIndex.Use(game.IndexPath, true, index => BackupCheck.Run(BackupStore.Open(PoeGame.PoE1, game.IndexPath, index), stop: TestContext.Current.CancellationToken));

        Assert.Equal((0, 3), (check.Good, check.Unknown.Count));
        var notice = MainWindowViewModel.CheckedNotice(check);
        Assert.Equal((NoticeKind.Warning, "0 of 3 originals are good. 3 originals cannot be checked, because the list has nothing to compare with"), (notice.Kind, notice.Text));
    }

    [Fact]
    public void A_rebuilt_list_proves_nothing_either() // BC-6: its hashes come from the archives
    {
        using var game = TwoArchives();
        File.WriteAllText(InBackup("poe1.backup.json"), "damaged");
        File.WriteAllText(InBackup("poe1.backup.json.previous"), "damaged");

        var check = BackupCheck.Run(BackupStore.Find(PoeGame.PoE1, game.IndexPath)!, stop: TestContext.Current.CancellationToken);

        Assert.Equal((0, 3), (check.Good, check.Unknown.Count));
    }

    [Fact]
    public async Task An_archive_in_use_is_not_damaged() // BC-7
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = TwoArchives();
        var window = await Open(game);
        using (new FileStream(InBackup("poe1.2.zip"), FileMode.Open, FileAccess.Read, FileShare.None))
            await window.CheckBackupCommand.ExecuteAsync(null);
        Assert.Equal(("error", "Another program is using the backup. Close it and check again."), (window.StatusKind, window.StatusText));

        await window.CheckBackupCommand.ExecuteAsync(null);
        Assert.Equal("All 3 originals are good", window.StatusText);
    }

    private sealed class StopAtOnce(CancellationTokenSource stop) : IProgress<(int Done, int Total)>
    {
        public void Report((int Done, int Total) value) => stop.Cancel();
    }

    [Fact]
    public void It_can_be_stopped() // BC-4
    {
        using var game = TwoArchives();
        using var stop = new CancellationTokenSource();
        var backup = game.Backup!;
        Assert.ThrowsAny<OperationCanceledException>(() => BackupCheck.Run(backup, new StopAtOnce(stop), stop.Token));
        Assert.Equal(3, BackupCheck.Run(backup, stop: TestContext.Current.CancellationToken).Good);
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }
}
