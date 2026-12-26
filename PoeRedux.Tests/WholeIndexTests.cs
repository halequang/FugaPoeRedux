using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A run that stops leaves the old game or the new one. The WI rules are in docs/product/parts.</summary>
public sealed class WholeIndexTests : IDisposable
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";

    // Enough files that the index fills several pages of the archive.
    private static Dictionary<string, byte[]> Files(string a = "a")
    {
        var files = new Dictionary<string, byte[]> { [A] = Text(a), [B] = Text("b"), [C] = Text(LongC) };
        for (var i = 0; i < 1500; i++)
            files.Add($"metadata/more/{i}.ot", Text(i + ""));
        return files;
    }

    private static string[] Texts(TestGame game) => [game.ReadText(A)!, game.ReadText(B)!, game.ReadText(C)!];
    private static readonly string LongC = new('c', 20000);

    public void Dispose()
    {
        (SwapStream.BeforeSwap, HeldStream.BeforeWrite, BusyFile.Flushed) = (null, null, null);
        AsArchive = false;
    }

    /// <summary>Keeps a file from being deleted, as a program does that has it open. Elsewhere than on Windows that takes its folder.</summary>
    private sealed class Held : IDisposable
    {
        private readonly FileStream? _file;
        private readonly string? _folder;

        public Held(string path)
        {
            if (OperatingSystem.IsWindows())
                _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            else
                File.SetUnixFileMode(_folder = Path.GetDirectoryName(path)!, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        public void Dispose()
        {
            _file?.Dispose();
            if (!OperatingSystem.IsWindows() && _folder is not null)
                File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void A_journal_that_cannot_be_deleted_costs_nothing() // WI-3, WI-5
    {
        AsArchive = true;
        // Long enough that the new bundle needs whole pages past the old end, which no journal holds.
        var large = string.Concat(Enumerable.Range(0, 20000));
        var files = Files();
        files[C] = Text(large);
        using var game = new TestGame(files);
        var before = new FileInfo(game.IndexPath).Length;
        Held? held = null;
        HeldStream.BeforeWrite = _ => held ??= new Held(Journal(game));

        var error = Record.Exception(() => game.Apply(Append("1", A, C)));

        HeldStream.BeforeWrite = null;
        Assert.True(File.Exists(Journal(game)));
        held!.Dispose();
        if (OperatingSystem.IsWindows()) // elsewhere the list is in the folder that is closed
            Assert.Null(error);
        Assert.True(new FileInfo(game.IndexPath).Length > before + 2 * HeldStream.PageSize);
        // The journal that stayed holds what the game has already.
        Assert.True(UnfinishedRun.Repair(game.IndexPath));
        Assert.False(File.Exists(Journal(game)));
        Assert.Equal(["a1", "b", large + "1"], Texts(game));
        game.Snapshot();
        Assert.Empty(game.Restore().UnknownFiles ?? []);
        Assert.Equal(["a", "b", large], Texts(game));
    }

    [Fact]
    public void One_more_patch_changes_no_bundle_that_the_game_uses() // WI-2
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var bundles = Directory.GetFiles(game.BundleFolder, "*.bundle.bin", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
        // The file of the first patch stays as it is, so nothing in its bundle is replaced.
        SwapStream.BeforeSwap = () => Assert.All(bundles, b => Assert.Equal(b.Value, Shared(b.Key)));
        game.Apply(Append("1", A), Append("1", B));
        SwapStream.BeforeSwap = null;
        Assert.Equal(["a1", "b1", LongC], Texts(game));

        SwapStream.BeforeSwap = () => throw new CrashException();
        var before = game.Snapshot();
        Assert.Throws<CrashException>(() => game.Apply(Append("1", A, C), Append("1", B)));
        SwapStream.BeforeSwap = null;
        Assert.Equal(before, game.Snapshot());
        game.Restore();
        Assert.Equal(["a", "b", LongC], Texts(game));
        Assert.Single(game.OurBundles); // the mark that says the game was restored
    }

    [Fact]
    public void An_old_bundle_that_cannot_be_deleted_does_not_fail_the_run() // WI-7, WI-8
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var old = Path.Combine(game.BundleFolder, "Folders", Assert.Single(game.OurBundles));
        Held? held = null;
        SwapStream.BeforeSwap = () => held = new Held(old);

        game.Apply(Append("2", A));

        SwapStream.BeforeSwap = null;
        held!.Dispose();
        Assert.Equal(["a2", "b", LongC], Texts(game));
        Assert.True(File.Exists(old));
        game.Apply(Append("3", A));
        Assert.False(File.Exists(old));
        Assert.Equal(["a3", "b", LongC], Texts(game));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_originals_and_their_list_are_on_the_drive_before_the_game_changes(bool archive)
    {
        AsArchive = archive;
        using var game = new TestGame(Files());
        var done = new List<string>();
        BusyFile.Flushed = f => done.Add(Path.GetFileName(f));
        SwapStream.BeforeSwap = () => done.Add("game");
        HeldStream.BeforeWrite = n => { if (n == 0) done.Add("game"); };

        game.Apply(Append("1", A));

        // The bytes of both, then the name of the last one: the drive gets names in their order.
        Assert.Equal(["poe1.zip.tmp", "poe1.backup.json.tmp", "poe1.backup.json", "game"], done.Take(4));
        if (!archive)
            Assert.Equal("_.index.bin", done[4]); // a restore deletes the backup after this
    }

    private static void StopAt(int write) => HeldStream.BeforeWrite = n =>
    {
        if (n == write)
            throw new CrashException();
    };

    private static string Journal(TestGame game) => UnfinishedRun.JournalOf(game.IndexPath);

    // The writes of the commit of the second apply, and the game before and after them.
    private static (int Writes, byte[] Before, byte[] After) Measure()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var writes = 0;
        byte[] before = [];
        HeldStream.BeforeWrite = n =>
        {
            if (n == 0)
                before = Shared(game.IndexPath);
            writes = n + 1;
        };
        game.Apply(Append("2", A, C));
        HeldStream.BeforeWrite = null;
        return (writes, before, File.ReadAllBytes(game.IndexPath));
    }

    private static byte[] Shared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    [Fact]
    public void Stopped_before_the_swap_the_old_index_is_whole() // WI-1, WI-2, WI-7
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var copy = Path.Combine(Path.GetDirectoryName(game.BundleFolder)!, "power cut");
        // What is on the drive at that moment is what a power cut leaves.
        SwapStream.BeforeSwap = () => Copy(game.BundleFolder, copy);
        game.Apply(Append("2", A, C));
        SwapStream.BeforeSwap = null;
        Assert.Equal(["a2", "b", LongC + "2"], Texts(game));

        Directory.Delete(game.BundleFolder, true);
        TestGame.MoveFolder(copy, game.BundleFolder);
        Assert.True(File.Exists(game.IndexPath + SwapStream.NewSuffix));
        Assert.Equal(2, game.OurBundles.Length);
        Assert.Equal(["a1", "b", LongC], Texts(game));

        game.Restore();
        Assert.Equal(["a", "b", LongC], Texts(game));
        Assert.False(File.Exists(game.IndexPath + SwapStream.NewSuffix));
        Assert.Single(game.OurBundles); // the mark that says the game was restored
    }

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, Shared(file));
        }
    }

    [Fact]
    public void An_index_that_another_program_holds_stays_as_it_is() // WI-8
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var before = game.Snapshot();
        FileStream? other = null;
        SwapStream.BeforeSwap = () => other = new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        var error = Record.Exception(() => game.Apply(Append("2", A, C)));
        other!.Dispose();
        SwapStream.BeforeSwap = null;

        Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
        Assert.Equal(before, game.Snapshot());
        game.Apply(Append("2", A, C));
        Assert.Equal(["a2", "b", LongC + "2"], Texts(game));
        game.Restore();
        Assert.Equal(["a", "b", LongC], Texts(game));
    }

    [Fact]
    public void An_archive_stopped_at_any_write_is_repaired() // WI-3, WI-5
    {
        AsArchive = true;
        var (writes, _, _) = Measure();
        Assert.True(writes > 6, writes + " writes");
        for (var stop = 0; stop < writes; stop++)
        {
            using var game = new TestGame(Files());
            game.Apply(Append("1", A));
            StopAt(stop);
            Assert.Throws<CrashException>(() => game.Apply(Append("2", A, C)));
            HeldStream.BeforeWrite = null;

            Assert.True(File.Exists(Journal(game)));
            Assert.Equal(InstallState.Unfinished, GameIndex.Check(game.IndexPath, PoeGame.PoE1).State);
            Assert.Throws<UnfinishedRunException>(() => game.Restore());
            Assert.True(UnfinishedRun.Repair(game.IndexPath));
            Assert.True(UnfinishedRun.CanReadAll(game.IndexPath, game.Backup!));
            Assert.False(File.Exists(Journal(game)));
            game.Snapshot(); // the records fill the archive
            Assert.Equal(["a2", "b", LongC + "2"], Texts(game));

            game.Restore();
            Assert.Equal(["a", "b", LongC], Texts(game));
        }
    }

    [Fact]
    public void Sectors_that_arrived_in_any_order_are_repaired() // WI-3, WI-5
    {
        AsArchive = true;
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        byte[] before = [], journal = [];
        HeldStream.BeforeWrite = n =>
        {
            if (n == 0)
                (before, journal) = (Shared(game.IndexPath), File.ReadAllBytes(Journal(game)));
        };
        game.Apply(Append("2", A, C));
        HeldStream.BeforeWrite = null;
        var after = File.ReadAllBytes(game.IndexPath);

        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            var mixed = (random.Next(2) == 0 ? before : after).ToArray();
            for (var at = 0; at < Math.Min(before.Length, after.Length); at += 512)
            {
                var size = Math.Min(512, Math.Min(before.Length, after.Length) - at);
                (random.Next(2) == 0 ? before : after).AsSpan(at, size).CopyTo(mixed.AsSpan(at));
                // A sector arrives whole: past the old end of the file the old one has zeros.
                if (size < 512 && mixed.Length > at + size && before.AsSpan(at, size).SequenceEqual(mixed.AsSpan(at, size)) && before.Length < after.Length)
                    mixed.AsSpan(at + size, Math.Min(512 - size, mixed.Length - at - size)).Clear();
            }
            File.WriteAllBytes(game.IndexPath, mixed);
            File.WriteAllBytes(Journal(game), journal);

            Assert.True(UnfinishedRun.Repair(game.IndexPath), "seed " + seed);
            Assert.Equal(["a2", "b", LongC + "2"], Texts(game));
            game.Snapshot();
        }
        game.Restore();
        Assert.Equal(["a", "b", LongC], Texts(game));
    }

    [Fact]
    public void Before_the_journal_is_whole_the_archive_is_the_old_one() // WI-3, WI-7
    {
        AsArchive = true;
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        byte[] before = [], journal = [];
        HeldStream.BeforeWrite = n =>
        {
            if (n == 0)
                (before, journal) = (Shared(game.IndexPath), File.ReadAllBytes(Journal(game)));
        };
        game.Apply(Append("2", A, C));
        HeldStream.BeforeWrite = null;

        foreach (var size in new[] { 0, 1, 31, 44, journal.Length / 2, journal.Length - 1 })
        {
            File.WriteAllBytes(game.IndexPath, before);
            File.WriteAllBytes(Journal(game), journal[..size]);
            Assert.False(UnfinishedRun.IsPending(game.IndexPath));
            Assert.False(File.Exists(Journal(game)));
            Assert.Equal(["a1", "b", LongC], Texts(game));
        }
        game.Restore();
        Assert.Equal(["a", "b", LongC], Texts(game));
    }

    [Fact]
    public void A_game_updated_since_is_left_alone() // WI-6
    {
        AsArchive = true;
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        StopAt(2);
        Assert.Throws<CrashException>(() => game.Apply(Append("2", A, C)));
        HeldStream.BeforeWrite = null;
        File.Delete(game.IndexPath);
        game.Install(Files("new a"));
        var updated = File.ReadAllBytes(game.IndexPath);

        Assert.False(UnfinishedRun.Repair(game.IndexPath));

        Assert.False(File.Exists(Journal(game)));
        Assert.Equal(updated, File.ReadAllBytes(game.IndexPath));
        Assert.Equal(InstallState.Known, GameIndex.Check(game.IndexPath, PoeGame.PoE1).State);
    }

    [Fact]
    public void A_game_that_cannot_be_read_after_all_is_reported() // WI-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        Assert.True(UnfinishedRun.CanReadAll(game.IndexPath, game.Backup!));
        File.WriteAllBytes(Path.Combine(game.BundleFolder, "Folders", game.OurBundles[0]), new byte[100]);
        Assert.False(UnfinishedRun.CanReadAll(game.IndexPath, game.Backup!));
        Assert.NotNull(game.Backup);
    }

    [Fact]
    public async Task The_window_offers_one_button_that_repairs() // WI-4, WI-5
    {
        AsArchive = true;
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        StopAt(1);
        Assert.Throws<CrashException>(() => game.Apply(Append("2", A, C)));
        HeldStream.BeforeWrite = null;
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        (AppSettings.FilePath, RunLog.LogDirectory) = (Path.Combine(folder, "settings.json"), Path.Combine(folder, "Logs"));
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await window.InstallCheck;

        Assert.Equal(("warning", UnfinishedRunException.Text), (window.StatusKind, window.StatusText));
        Assert.True(window.OffersRepair);
        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.False(window.RestoreCommand.CanExecute(null));
        Assert.False(window.DeleteBackupCommand.CanExecute(null));
        Assert.All([window.ApplyTip, window.RestoreTip, window.DeleteTip], tip => Assert.Equal(UnfinishedRunException.Text, tip));

        await window.RepairCommand.ExecuteAsync(null);

        Assert.Equal(("success", MainWindowViewModel.RepairedText), (window.StatusKind, window.StatusText));
        Assert.False(window.OffersRepair);
        Assert.NotNull(game.Backup);
        Assert.True(window.RestoreCommand.CanExecute(null));
        await window.RestoreCommand.ExecuteAsync(null);
        Assert.Equal(["a", "b", LongC], Texts(game));
    }
}
