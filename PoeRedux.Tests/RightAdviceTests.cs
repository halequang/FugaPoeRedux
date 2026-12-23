using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>The next step after an error. The RA rules are in docs/product/requirements.md.</summary>
public class RightAdviceTests
{
    private const string A = "metadata/a.ot";

    // Long enough that half a bundle is missing something.
    private static Dictionary<string, byte[]> Files() =>
        new() { [A] = Text(string.Concat(Enumerable.Range(0, 9000).Select(i => i.ToString()))) };

    private static string Bundle(TestGame game) => Path.Combine(game.BundleFolder, "Data", "0.bundle.bin");

    private static void Halve(string file) => File.WriteAllBytes(file, File.ReadAllBytes(file)[..(int)(new FileInfo(file).Length / 2)]);

    private static string? Advice(TestGame game)
    {
        var error = Record.Exception(() => { game.Apply(Append("1", A)); });
        Assert.NotNull(error);
        return ErrorAdvice.For(error, game.IndexPath);
    }

    private static IOException WindowsError(int code, string message = "") => new(message, unchecked((int)0x80070000) | code);

    [Fact]
    public void A_file_in_use_asks_to_close_the_game() // RA-1
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = new TestGame(Files());
        using (new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(ErrorAdvice.InUse, Advice(game));

        Assert.Equal(1, game.Apply(Append("1", A)).FilesWritten);
    }

    [Fact]
    public void Only_a_file_in_use_asks_for_it() // RA-1
    {
        Assert.Contains("Close the game", ErrorAdvice.InUse);
        Assert.All([ErrorAdvice.NoRight, ErrorAdvice.Damaged, ErrorAdvice.DriveFull("D:")], a => Assert.DoesNotContain("lose the game", a));
    }

    [Fact]
    public void A_read_only_file_is_a_missing_right() // RA-2
    {
        using var game = new TestGame(Files());
        File.SetAttributes(game.IndexPath, FileAttributes.ReadOnly);
        try { Assert.Equal(ErrorAdvice.NoRight, Advice(game)); }
        finally { File.SetAttributes(game.IndexPath, FileAttributes.Normal); }
    }

    [Theory]
    [InlineData(112)]
    [InlineData(39)]
    public void A_full_drive_is_named(int code) // RA-2
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Drives have letters only on Windows.");
        var (game, backup) = (@"Q:\Game\_.index.bin", Path.GetPathRoot(BackupStore.BackupDirectory)!.TrimEnd('\\'));

        Assert.Equal("Free some space on drive Q:, then retry.", ErrorAdvice.For(WindowsError(code, @"There is not enough space on the disk. : 'Q:\Game\x.bin'"), game));
        Assert.Equal($"Free some space on drive {backup}, then retry.",
            ErrorAdvice.For(WindowsError(code, $"There is not enough space on the disk. : '{BackupStore.BackupDirectory}\\x.zip'"), game));
        // Without a file, the drive that has a known room is taken: there is no Q:.
        Assert.Equal($"Free some space on drive {backup}, then retry.", ErrorAdvice.For(WindowsError(code), game));
    }

    [Fact]
    public void A_broken_game_file_asks_to_verify() // RA-2
    {
        using var game = new TestGame(Files());
        Halve(game.IndexPath);
        Assert.Equal(ErrorAdvice.Damaged, Advice(game));
    }

    [Fact]
    public void An_archive_without_the_index_asks_to_verify() // RA-2
    {
        var before = AsArchive;
        AsArchive = true;
        try
        {
            using var game = new TestGame(Files());
            var bytes = File.ReadAllBytes(game.IndexPath);
            bytes.AsSpan(4).Fill(7);
            File.WriteAllBytes(game.IndexPath, bytes);
            Assert.Equal(ErrorAdvice.Damaged, Advice(game));
        }
        finally { AsArchive = before; }
    }

    [Theory]
    [InlineData("gone")]
    [InlineData("folder gone")]
    [InlineData("half")]
    [InlineData("other bytes")] // Oodle refuses them
    public void A_broken_bundle_asks_to_verify(string what) // RA-2
    {
        if (AsArchive)
            return; // its bundles are inside the archive
        using var game = new TestGame(Files());
        var bundle = Bundle(game);
        switch (what)
        {
            case "gone": File.Delete(bundle); break;
            case "folder gone": Directory.Delete(Path.GetDirectoryName(bundle)!, true); break;
            case "half": Halve(bundle); break;
            default:
                Assert.SkipUnless(OperatingSystem.IsWindows(), "The stand-in for Oodle does not check.");
                var bytes = File.ReadAllBytes(bundle);
                for (var i = 80; i < bytes.Length; i++)
                    bytes[i] = (byte)(i * 7 + 3);
                File.WriteAllBytes(bundle, bytes);
                break;
        }
        Assert.Equal(ErrorAdvice.Damaged, Advice(game));
    }

    [Fact]
    public void A_missing_table_asks_to_verify() // RA-2; the patch that needs it is left out, see OneBadPatchTests
    {
        using var game = new TestGame(Files());
        var uniques = new Patches.UniqueItems(PoeGame.PoE1);
        uniques.Selected.Add("Headhunter");
        var notice = MainWindowViewModel.AppliedNotice([uniques], game.Apply(uniques));
        Assert.Contains("verify the game files in your launcher", notice.Text);
    }

    [Fact]
    public void Nothing_is_advised_when_the_cause_is_not_known() // RA-3
    {
        Assert.All<Exception>([new InvalidDataException("Unsupported layout."), new InvalidOperationException("x"), new Exception("x"), new IOException("x"), new OutOfMemoryException(),
            // The game's folder is fine in these.
            new UnauthorizedAccessException($"Access to the path '{BackupStore.BackupDirectory}\\poe1.zip' is denied."),
            new FileNotFoundException($"Could not find file '{BackupStore.BackupDirectory}\\poe1.zip'.")],
            e => Assert.Null(ErrorAdvice.For(e, "_.index.bin")));
    }

    [Fact]
    public void The_first_error_of_several_counts() =>
        Assert.Equal(ErrorAdvice.InUse, ErrorAdvice.For(new AggregateException(new AggregateException(WindowsError(32))), "_.index.bin"));

    [Fact]
    public async Task The_window_gives_the_step_and_the_log_the_error() // RA-4
    {
        using var game = new TestGame(Files());
        var window = await Open(game);
        Halve(game.IndexPath);

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(("error", ErrorAdvice.Damaged), (window.StatusKind, window.StatusText));
        Assert.Contains(nameof(EndOfStreamException), Log());
    }

    [Theory]
    [InlineData("It broke", "Error: It broke. The log has the details.")]
    [InlineData("It broke.", "Error: It broke. The log has the details.")]
    public void An_unknown_error_is_shown_without_advice(string message, string shown) => // RA-3
        Assert.Equal(new Notice(NoticeKind.Error, Phrase.Raw(shown)), MainWindowViewModel.ErrorNotice(new InvalidOperationException(message), "_.index.bin"));

    [Fact]
    public async Task A_game_patched_under_another_path_keeps_its_message() // RA-2
    {
        using var first = new TestGame(Files());
        first.Apply(Append("1", A));
        using var copy = Beside(first, Files());
        copy.CopyFrom(first);
        var window = await Open(copy);

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(("error", $"This game was patched as {first.IndexPath}, and its originals are kept there. Choose that file, or verify the game files in your launcher first."),
            (window.StatusKind, window.StatusText));
    }

    private static async Task<MainWindowViewModel> Open(TestGame game)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.InstallCheck;
        return window;
    }

    private static string Log() => File.ReadAllText(Directory.GetFiles(RunLog.LogDirectory, "* apply *").Single());
}
