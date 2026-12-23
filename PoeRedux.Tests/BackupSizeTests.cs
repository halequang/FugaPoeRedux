using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>What Delete backup frees. The BZ rules are in docs/product/requirements.md.</summary>
public sealed class BackupSizeTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    // Text that does not compress, so that the archives outweigh the list.
    private static Dictionary<string, byte[]> Files(int seed)
    {
        var random = new Random(seed);
        byte[] Noise() => [.. Enumerable.Range(0, 200_000).Select(_ => (byte)random.Next(33, 126))];
        return new() { [A] = Noise(), [B] = Noise() };
    }

    private static long Folder() => !Directory.Exists(BackupStore.BackupDirectory) ? 0
        : new DirectoryInfo(BackupStore.BackupDirectory).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);

    private static void AssertFrees(BackupStore store)
    {
        var (said, before) = (store.ArchiveBytes(), Folder());
        Assert.InRange(said, 100_000, before);
        store.DeleteOriginals();
        // The list of the files that are still patched stays, and gets a little shorter.
        Assert.InRange(before - Folder(), said, said + 2_000);
        Assert.Equal(0, store.ArchiveBytes());
    }

    [Fact]
    public void It_is_what_the_folder_shrinks_by_for_each_install() // BZ-3
    {
        using var first = new TestGame(Files(1));
        first.Apply(Append("1", A));
        first.Apply(Append("1", A, B)); // a second archive
        using var second = Beside(first, Files(2));
        second.Apply(Append("1", A));
        Assert.Equal(2, first.Backup!.Archives.Count);
        var other = second.Backup!.ArchiveBytes();

        AssertFrees(first.Backup!);

        Assert.Equal(other, second.Backup!.ArchiveBytes());
        AssertFrees(second.Backup!);
    }

    [Fact]
    public void Archives_that_are_set_aside_or_unfinished_count_as_they_are_deleted_too()
    {
        using var game = new TestGame(Files(1));
        game.Apply(Append("1", A));
        File.WriteAllBytes(Path.Combine(BackupStore.BackupDirectory, "poe1.7.zip.broken"), new byte[50_000]);
        File.WriteAllBytes(Path.Combine(BackupStore.BackupDirectory, "poe1.8.zip.tmp"), new byte[50_000]);
        AssertFrees(game.Backup!);
    }

    [Fact]
    public void An_archive_that_another_program_holds_is_not_opened() // BZ-3
    {
        using var game = new TestGame(Files(1));
        game.Apply(Append("1", A));
        var store = game.Backup!;
        var bytes = store.ArchiveBytes();
        using var held = new FileStream(store.Archives[0], FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal(bytes, store.ArchiveBytes());
    }

    [Theory]
    [InlineData(1_288_490_189L, @"C:\Users\x", "This frees 1.2 GB on drive C:. Restore original")]
    [InlineData(5_600_000L, @"d:\x", "This frees 5 MB on drive d:. Restore original")]
    [InlineData(10L, @"\\server\share\x", "This frees less than 1 MB. Restore original")]
    [InlineData(0L, @"C:\x", "Restore original")]
    public void The_question_says_it(long bytes, string folder, string start) // BZ-1
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || !start.Contains(" on drive ", StringComparison.Ordinal), "Drives have letters only on Windows.");
        Assert.StartsWith(start, MainWindowViewModel.DeleteBackupWarning(1, bytes, folder), StringComparison.Ordinal);
    }
}
