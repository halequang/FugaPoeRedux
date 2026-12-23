using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>The checks before Apply and Restore write. The AP rules are in docs/product/requirements.md.</summary>
public class PreflightTests
{
    private const string A = "metadata/a.ot";

    private static Dictionary<string, byte[]> Files() =>
        new() { [A] = Text(string.Concat(Enumerable.Range(0, 9000).Select(i => i.ToString()))) };

    private static readonly IPatch Patch = Append("1", A);

    // As the window runs it: the checks before opening, then the run with the rest of them.
    private static PatchResult Run(TestGame game, Preflight preflight, bool restore = false)
    {
        preflight.BeforeOpening();
        return GameIndex.Use(game.IndexPath, parsePaths: !restore, index =>
        {
            var store = BackupStore.Open(PoeGame.PoE1, game.IndexPath, index);
            return restore ? PatchRunner.Restore(index, store, preflight: preflight) : PatchRunner.Run(index, [Patch], store, preflight: preflight);
        });
    }

    private static Preflight Checks(TestGame game, bool restore = false, Func<string, long?>? free = null, List<string>? log = null) =>
        new(game.IndexPath, PoeGame.PoE1, restore, log is null ? null : log.Add) { FreeSpace = free ?? (_ => long.MaxValue) };

    private static Dictionary<string, string> Backups() => Directory.Exists(BackupStore.BackupDirectory)
        ? Directory.GetFiles(BackupStore.BackupDirectory, "*", SearchOption.AllDirectories).ToDictionary(f => f, f => BackupStore.Hash(File.ReadAllBytes(f)))
        : [];

    // AP-7: a check that failed changed nothing and left no test file.
    private static void Unchanged(TestGame game, Dictionary<string, string> files, Dictionary<string, string> backups)
    {
        Assert.Equal(files, game.Snapshot());
        Assert.Equal(backups, Backups());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(game.IndexPath)!, "PoeRedux-*.tmp"));
    }

    private static string Fails(TestGame game, Preflight preflight, bool restore = false)
    {
        var (files, backups) = (game.Snapshot(), Backups());
        var error = Assert.Throws<PreflightException>(() => Run(game, preflight, restore));
        Unchanged(game, files, backups);
        return error.Message;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_running_game_is_found_by_its_file(bool archive) // AP-1, AP-2, AP-5
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        AsArchive = archive;
        try
        {
            using var game = new TestGame(Files());
            game.Apply(Patch);
            // The game reads its file and lets others read it too.
            using (new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Equal("Close Path of Exile, then apply again.", Fails(game, Checks(game)));
                Assert.Equal("Close Path of Exile, then restore again.", Fails(game, Checks(game, restore: true), restore: true));
            }
            Assert.Equal(0, Run(game, Checks(game)).FilesWritten);
        }
        finally
        {
            AsArchive = false;
        }
    }

    [Fact]
    public void The_message_names_the_game() // AP-1
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = new TestGame(Files());
        using var _ = new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Assert.Throws<PreflightException>(() => new Preflight(game.IndexPath, PoeGame.PoE2, false).BeforeOpening());
        Assert.Equal("Close Path of Exile 2, then apply again.", error.Message);
    }

    [Fact]
    public void A_file_that_cannot_be_written_says_so() // AP-1
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The read-only attribute stops writes on Windows.");
        using var game = new TestGame(Files());
        File.SetAttributes(game.IndexPath, FileAttributes.ReadOnly);
        try
        {
            Assert.Equal("Windows does not let PoeRedux change this folder. Check that it is not read-only, then apply again.", Fails(game, Checks(game)));
        }
        finally
        {
            File.SetAttributes(game.IndexPath, FileAttributes.Normal);
        }
    }

    [Fact]
    public void A_missing_bundle_stops_the_run_before_it_reads() // AP-1
    {
        using var game = new TestGame(Files());
        var log = new List<string>();
        File.Delete(Path.Combine(game.BundleFolder, "Data", "0.bundle.bin"));

        Assert.Equal("A game file is missing. Verify the game files in your launcher, then apply again.", Fails(game, Checks(game, log: log)));
        Assert.Contains(log, l => l.Contains("0.bundle.bin", StringComparison.Ordinal));
    }

    [Fact]
    public void Too_little_room_stops_the_run() // AP-1, AP-3, AP-4
    {
        using var game = new TestGame(Files());
        var message = Fails(game, Checks(game, free: _ => 0));
        Assert.Matches(@"\ADrive .+ needs up to 1 MB more\. Free some space, then apply again\.\z", message);
    }

    [Fact]
    public void One_drive_must_hold_the_game_part_and_the_backup_together() // AP-3
    {
        using var game = new TestGame(Files());
        Assert.Equal(Path.GetPathRoot(game.IndexPath), Path.GetPathRoot(BackupStore.BackupDirectory));
        var asked = new List<string>();
        // Room for each part alone, but not for both: the file is written twice, patched and as an original.
        var size = Files()[A].Length;
        Fails(game, Checks(game, free: d => { asked.Add(d); return size + 100; }));
        Assert.Single(asked);
    }

    [Fact]
    public void A_drive_that_cannot_tell_its_room_does_not_stop_the_run() // AP-6
    {
        using var game = new TestGame(Files());
        var log = new List<string>();
        Assert.Equal(1, Run(game, Checks(game, free: _ => null, log: log)).FilesWritten);
        Assert.Contains(log, l => l.StartsWith("preflight: free space on", StringComparison.Ordinal));
    }

    [Fact]
    public void Enough_room_lets_the_run_go_on()
    {
        using var game = new TestGame(Files());
        Assert.Equal(1, Run(game, Checks(game, free: _ => 100L << 20)).FilesWritten);
        Assert.Equal(1, Run(game, Checks(game, restore: true), restore: true).FilesRestored);
    }

    [Fact]
    public void The_checks_before_reading_are_quick() // AP-8
    {
        using var game = new TestGame(Files());
        var checks = Checks(game);
        checks.BeforeOpening();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        checks.BeforeOpening();
        Assert.InRange(clock.ElapsedMilliseconds, 0, 500);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(game.IndexPath)!, "PoeRedux-*.tmp"));
    }

    [Theory]
    [InlineData(1L << 20, "1 MB")]
    [InlineData((1L << 20) + 1, "2 MB")]
    [InlineData(1_500_000_000L, "1.4 GB")]
    public void Sizes_are_rounded_up(long bytes, string text) // AP-4
    {
        Assert.Equal(text, Preflight.Size(bytes));
    }
}
