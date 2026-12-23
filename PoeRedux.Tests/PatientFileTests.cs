using PoeRedux.Models;
using PoeRedux.Services;
using System.Diagnostics;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>PoE Redux's own files while another program, such as a virus scanner, holds them for a moment.</summary>
public sealed class PatientFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("poeredux-patient-").FullName;
    private string Target => Path.Combine(_folder, "list.json");

    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>Opens a file as a scanner does, and lets it go after a moment.</summary>
    private static Task Hold(string path, int milliseconds, FileShare share = FileShare.Read)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, share);
        return Task.Run(async () =>
        {
            await Task.Delay(milliseconds);
            stream.Dispose();
        });
    }

    [Theory]
    [InlineData("list.json")] // the rename: access denied
    [InlineData("list.json.tmp")] // the write: in use
    public async Task A_file_held_for_a_moment_is_still_written(string held)
    {
        File.WriteAllText(Target, "old");
        File.WriteAllText(Target + ".tmp", "left over");
        var scanner = Hold(Path.Combine(_folder, held), 150);

        PatientFile.Replace(Target, "new", PatientFile.Backup);

        await scanner;
        Assert.Equal("new", File.ReadAllText(Target));
        Assert.False(File.Exists(Target + ".tmp"));
    }

    [Fact]
    public void A_file_that_stays_held_fails_after_the_wait_and_keeps_its_bytes()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace an open file.");
        File.WriteAllText(Target, "old");
        var start = Stopwatch.GetTimestamp();

        using (new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<UnauthorizedAccessException>(() => PatientFile.Replace(Target, "new", TimeSpan.FromMilliseconds(100)));

        Assert.InRange(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 50, 1500);
        Assert.Equal("old", File.ReadAllText(Target));
    }

    [Fact]
    public void Other_errors_are_not_tried_again()
    {
        var tries = 0;

        Assert.Throws<DirectoryNotFoundException>(() => PatientFile.Try(() =>
        {
            tries++;
            throw new DirectoryNotFoundException();
        }, PatientFile.Backup));

        Assert.Equal(1, tries);
    }

    [Fact]
    public async Task Apply_waits_for_the_backup_list()
    {
        const string a = "metadata/a.ot";
        using var game = new TestGame(new Dictionary<string, byte[]> { [a] = Text("a") });
        game.Apply(Append("1", a));
        var scanner = Hold(Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json"), 300);

        game.Apply(Append("2", a));

        await scanner;
        Assert.Equal("a2", game.ReadText(a));
        game.Restore();
        Assert.Equal("a", game.ReadText(a));
    }

    [Fact]
    public async Task Settings_wait_for_their_file()
    {
        var before = AppSettings.FilePath;
        AppSettings.FilePath = Path.Combine(_folder, "settings.json");
        try
        {
            var settings = new AppSettings();
            settings.Save();
            var scanner = Hold(AppSettings.FilePath, 80);
            settings.Game = PoeGame.PoE2;

            Assert.True(settings.Save());

            await scanner;
            Assert.Equal(PoeGame.PoE2, AppSettings.Load().Game);
        }
        finally { AppSettings.FilePath = before; }
    }
}
