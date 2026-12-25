using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Services;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Files that another program holds for a moment, as a virus scanner does.</summary>
public class BusyFileTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    private static string InBackup(string name) => Path.Combine(BackupStore.BackupDirectory, name);

    private static TestGame Game()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        return new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });
    }

    // Others may read the file meanwhile, but not rename, replace or delete it.
    private static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    private static void HoldBriefly(string path, int milliseconds)
    {
        var held = Hold(path);
        _ = Task.Delay(milliseconds).ContinueWith(_ => held.Dispose(), TaskScheduler.Default);
    }

    [Theory]
    [InlineData(PatchStage.Writing)] // the save before the game changes
    [InlineData(PatchStage.Saving)] // the save after it
    public void A_backup_list_in_use_for_a_moment_does_not_stop_an_apply(PatchStage stage)
    {
        using var game = Game();
        game.Apply(Append("1", A));
        var held = false;

        game.Apply(new RunAt(stage, () => { HoldBriefly(InBackup("poe1.backup.json"), 300); held = true; }), Append("2", A, B));

        Assert.True(held);
        Assert.Equal(("a2", "b2"), (game.ReadText(A), game.ReadText(B)));
        game.Restore();
        Assert.Equal(("a", "b"), (game.ReadText(A), game.ReadText(B)));
    }

    [Fact]
    public void A_new_archive_in_use_for_a_moment_does_not_stop_an_apply()
    {
        using var game = Game();
        BackupSession.Written = path => HoldBriefly(path, 300);
        try { game.Apply(Append("1", A)); }
        finally { BackupSession.Written = null; }

        Assert.Equal("a1", game.ReadText(A));
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }

    [Theory]
    [InlineData("")] // the old index
    [InlineData(SwapStream.NewSuffix)] // the new one, just written
    public void An_index_in_use_for_a_moment_does_not_stop_a_run(string suffix) // WI-8
    {
        using var game = Game();
        var held = 0;
        SwapStream.BeforeSwap = () =>
        {
            held++;
            var other = new FileStream(game.IndexPath + suffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _ = Task.Delay(300).ContinueWith(_ => other.Dispose(), TaskScheduler.Default);
        };
        try
        {
            game.Apply(Append("1", A));
            Assert.Equal(("a1", "b"), (game.ReadText(A), game.ReadText(B)));
            game.Restore();
        }
        finally { SwapStream.BeforeSwap = null; }

        Assert.Equal(2, held);
        Assert.Equal(("a", "b"), (game.ReadText(A), game.ReadText(B)));
        Assert.False(File.Exists(game.IndexPath + SwapStream.NewSuffix));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(4000)] // longer than a run waits
    public void A_new_index_that_cannot_be_opened_again_is_still_the_new_one(int milliseconds) // WI-2, WI-8
    {
        using var game = Game();
        game.Apply(Append("1", A));
        FileStream? other = null;
        // It lets the file be renamed, but not opened.
        SwapStream.BeforeSwap = () =>
        {
            other = new FileStream(game.IndexPath + SwapStream.NewSuffix, FileMode.Open, FileAccess.Read, FileShare.Delete);
            _ = Task.Delay(milliseconds).ContinueWith(_ => other.Dispose(), TaskScheduler.Default);
        };
        try { game.Apply(Append("2", A, B)); }
        finally
        {
            SwapStream.BeforeSwap = null;
            other?.Dispose();
        }

        Assert.Equal(("a2", "b2"), (game.ReadText(A), game.ReadText(B)));
        game.Restore();
        Assert.Equal(("a", "b"), (game.ReadText(A), game.ReadText(B)));
    }

    [Fact]
    public void An_index_that_another_program_changes_between_the_tries_is_left_alone() // WI-8
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "_.index.bin");
        File.WriteAllText(path, "old");
        using var stream = new SwapStream(path);
        stream.Write("new"u8);
        FileStream? other = null;
        // It holds the index, and marks it as written. A real writer has to hit the moment when it is closed.
        SwapStream.BeforeSwap = () =>
        {
            other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        };
        try
        {
            var error = Assert.Throws<IOException>(stream.Flush);
            Assert.Contains(path, error.Message);
            Assert.Equal(ErrorAdvice.InUse, ErrorAdvice.For(error, path));
        }
        finally
        {
            SwapStream.BeforeSwap = null;
            other?.Dispose();
        }

        using var now = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Assert.Equal("old", new StreamReader(now).ReadToEnd());
        Assert.False(File.Exists(path + SwapStream.NewSuffix));
    }

    [Fact]
    public void An_index_that_cannot_be_opened_between_the_tries_gets_no_other_try() // WI-8
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace a read-only file.");
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "_.index.bin");
        File.WriteAllText(path, "old");
        using var stream = new SwapStream(path);
        stream.Write("new"u8);
        Task? free = null;
        // Read-only refuses the swap and the opening after it, as a program does that came first. A later try would succeed.
        SwapStream.BeforeSwap = () =>
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
            free = Task.Delay(300).ContinueWith(_ => File.SetAttributes(path, FileAttributes.Normal), TaskScheduler.Default);
        };
        try { Assert.Throws<UnauthorizedAccessException>(stream.Flush); }
        finally
        {
            SwapStream.BeforeSwap = null;
            free?.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.False(File.Exists(path + SwapStream.NewSuffix));
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("poeredux-swap-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }

    [Fact]
    public void A_list_that_stays_in_use_stops_the_run_before_the_game_changes()
    {
        using var game = Game();
        game.Apply(Append("1", A));
        var before = game.Snapshot()["_.index.bin"];
        FileStream? held = null;

        var error = Assert.ThrowsAny<Exception>(() =>
            game.Apply(new RunAt(PatchStage.Writing, () => held ??= Hold(InBackup("poe1.backup.json"))), Append("2", A, B)));
        held!.Dispose();

        Assert.Contains("poe1.backup.json", error.Message); // the player learns which file
        Assert.Equal(before, game.Snapshot()["_.index.bin"]);
        Assert.Equal(("a1", "b"), (game.ReadText(A), game.ReadText(B)));
        game.Apply(Append("2", A, B));
        game.Restore();
        Assert.Equal(("a", "b"), (game.ReadText(A), game.ReadText(B)));
    }

    [Fact]
    public void An_old_archive_that_cannot_be_deleted_does_not_spoil_a_restore()
    {
        using var game = Game();
        game.Apply(Append("1", A));
        File.SetAttributes(InBackup("poe1.zip"), FileAttributes.ReadOnly); // gives access denied
        try
        {
            game.Restore();
            Assert.Equal("a", game.ReadText(A));
        }
        finally { File.SetAttributes(InBackup("poe1.zip"), FileAttributes.Normal); }
    }

    [Fact]
    public void Settings_in_use_for_a_moment_are_saved()
    {
        using var game = Game(); // for its folder
        AppSettings.FilePath = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "settings.json");
        var settings = new AppSettings();
        settings.Save();
        HoldBriefly(AppSettings.FilePath, 100);
        settings.Game = PoeGame.PoE2;

        Assert.True(settings.Save());

        Assert.Equal(PoeGame.PoE2, AppSettings.Load().Game);
    }

    [Fact]
    public void A_leftover_temporary_file_in_use_for_a_moment_is_written()
    {
        using var game = Game(); // for its folder
        var path = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "list.json");
        File.WriteAllText(path, "old");
        File.WriteAllText(path + ".tmp", "left over");
        HoldBriefly(path + ".tmp", 150);

        BusyFile.Write(path, "new", BusyFile.RunPatience);

        Assert.Equal("new", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Other_errors_are_not_tried_again()
    {
        var tries = 0;
        Assert.Throws<DirectoryNotFoundException>(() => BusyFile.Try(() =>
        {
            tries++;
            throw new DirectoryNotFoundException();
        }, BusyFile.RunPatience));
        Assert.Equal(1, tries);
    }
}
