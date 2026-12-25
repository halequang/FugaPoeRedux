using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>When the backup was last good. The BC rules from 8 on are in docs/product/window-additions.md.</summary>
public sealed class LastBackupCheckTests : IDisposable
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";
    private readonly (string Settings, string Logs) _before = (AppSettings.FilePath, RunLog.LogDirectory);

    public void Dispose()
    {
        Phrase.Language = Language.English;
        (AppSettings.FilePath, RunLog.LogDirectory) = _before;
    }

    private static string Archive(string name = "poe1.zip") => Path.Combine(BackupStore.BackupDirectory, name);

    private static TestGame Patched()
    {
        var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });
        game.Apply(Append("1", A));
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.Save();
        return game;
    }

    private static async Task<MainWindowViewModel> Open()
    {
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await window.InstallCheck;
        return window;
    }

    private static async Task<MainWindowViewModel> Checked()
    {
        var window = await Open();
        await window.CheckBackupCommand.ExecuteAsync(null);
        return window;
    }

    private static string Today => Phrase.Day(DateTime.Now).English;

    [Fact]
    public async Task A_good_check_is_dated_also_after_a_restart() // BC-8, BC-11
    {
        using var game = Patched();
        var window = await Open();
        Assert.Equal("Check the backup", window.CheckText);
        Assert.Equal("success", window.StatusKind); // no date is no warning
        var backup = Directory.GetFiles(BackupStore.BackupDirectory).ToDictionary(f => f, File.ReadAllBytes);
        var told = new HashSet<string?>();
        window.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        await window.CheckBackupCommand.ExecuteAsync(null);

        Assert.Equal("Check the backup, last good on " + Today, window.CheckText);
        Assert.Contains(nameof(window.CheckText), told);
        window = await Open();
        Assert.Equal("Check the backup, last good on " + Today, window.CheckText);
        // An older version opens the backup as before: nothing in it changed.
        Assert.Equal(backup, Directory.GetFiles(BackupStore.BackupDirectory).ToDictionary(f => f, File.ReadAllBytes));
    }

    [Fact]
    public async Task An_Apply_that_adds_an_original_ends_the_date() // BC-10
    {
        using var game = Patched();
        await Checked();

        game.Apply(Append("2", A)); // nothing new to back up
        Assert.NotNull((await Open()).LastGood);

        game.Apply(Append("2", A, B));
        var window = await Open();
        Assert.Equal((null, "Check the backup"), (window.LastGood, window.CheckText));
        await window.CheckBackupCommand.ExecuteAsync(null);
        Assert.NotNull(window.LastGood);
    }

    [Fact]
    public async Task A_new_backup_after_a_Restore_is_not_the_checked_one()
    {
        using var game = Patched();
        await Checked();
        game.Restore();
        Assert.Null((await Open()).LastGood);

        game.Apply(Append("1", A));
        File.SetLastWriteTimeUtc(Archive(), DateTime.UtcNow.AddMinutes(1)); // the clock can be too coarse for a test
        Assert.Null((await Open()).LastGood);
    }

    [Fact]
    public async Task A_damaged_original_removes_the_date() // BC-9
    {
        using var game = Patched();
        var window = await Checked();
        var (good, when) = (File.ReadAllBytes(Archive()), File.GetLastWriteTimeUtc(Archive()));
        var bad = good.ToArray();
        bad.AsSpan(30, 40).Fill(0xAA);
        File.WriteAllBytes(Archive(), bad);
        File.SetLastWriteTimeUtc(Archive(), when); // as a failing drive leaves it

        await window.CheckBackupCommand.ExecuteAsync(null);

        Assert.Equal(("warning", null), (window.StatusKind, window.LastGood));
        // Removed, not only hidden: the good file back does not bring it back.
        File.WriteAllBytes(Archive(), good);
        File.SetLastWriteTimeUtc(Archive(), when);
        Assert.Null((await Open()).LastGood);
    }

    [Fact]
    public async Task A_stopped_check_removes_the_date() // BC-9
    {
        using var game = Patched();
        var window = await Checked();
        Assert.NotNull(window.LastGood);
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(window.IsChecking) && window.IsChecking)
                window.StopCheckCommand.Execute(null);
        };

        await window.CheckBackupCommand.ExecuteAsync(null);

        Assert.Equal("The check was stopped. Nothing was changed.", window.StatusText);
        Assert.Null(window.LastGood);
        Assert.Null((await Open()).LastGood);
    }

    [Fact]
    public async Task An_archive_that_changed_or_is_gone_is_not_the_checked_one()
    {
        using var game = Patched();
        await Checked();
        File.SetLastWriteTimeUtc(Archive(), DateTime.UtcNow.AddDays(-3));
        Assert.Null((await Open()).LastGood);

        await Checked();
        File.Delete(Archive());
        Assert.Null((await Open()).LastGood);
    }

    [Fact]
    public void Originals_without_a_hash_are_never_remembered() // BC-9
    {
        using var game = Patched();
        File.WriteAllText(Archive("poe1.backup.json"), "damaged");
        File.Delete(Archive("poe1.backup.json.previous"));
        Assert.Null(LastBackupCheck.Of(BackupStore.Find(PoeGame.PoE1, game.IndexPath)!, game.IndexPath, DateTime.UtcNow));
    }

    [Fact]
    public void Each_install_has_its_own_date() // BC-8
    {
        using var game = Patched();
        var settings = new GameSettings();
        var day = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var installs = Enumerable.Range(0, GameSettings.MaxRecent + 1).Select(i => Path.GetFullPath($"/games/{i}/_.index.bin")).ToList();
        for (var i = 0; i < installs.Count; i++)
            settings.SetCheck(installs[i], LastBackupCheck.Of(game.Backup!, installs[i], day.AddDays(i)));

        Assert.Null(settings.CheckOf(installs[0])); // the oldest goes
        Assert.Equal(day.AddDays(3), settings.CheckOf(installs[3])!.When);
        Assert.True(settings.SetCheck(installs[3], null));
        Assert.False(settings.SetCheck(installs[3], null));
        Assert.NotNull(settings.CheckOf(installs[4]));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("[7, null, {}]")]
    [InlineData("""[{ "install": "INSTALL", "when": "yesterday", "archives": {} }]""")]
    [InlineData("""[{ "install": "INSTALL", "when": "2026-12-23T00:00:00.0000000Z", "archives": { "poe1.zip": 7 } }]""")]
    public async Task A_saved_date_that_is_not_valid_is_nothing(string checks) // BC-11
    {
        using var game = Patched();
        var saved = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!;
        saved["games"]!["PoE1"]!["checks"] = JsonNode.Parse(checks.Replace("INSTALL", game.IndexPath.Replace('\\', '/')));
        File.WriteAllText(AppSettings.FilePath, saved.ToJsonString());

        var window = await Open();

        Assert.Equal((null, "Check the backup", "success"), (window.LastGood, window.CheckText, window.StatusKind));
    }

    [Fact]
    public void The_day_is_written_as_the_language_does()
    {
        var day = new DateTime(2026, 12, 3);
        Assert.Equal(("3 Dec 2026", "03/12/2026"), (Phrase.Day(day).English, Phrase.Day(day).In(Language.Vietnamese)));
    }
}
