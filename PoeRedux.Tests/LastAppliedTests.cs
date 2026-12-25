using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>When patches were last applied. The LR rules are in docs/product/requirements.md.</summary>
public class LastAppliedTests : IDisposable
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";
    private readonly (string Settings, string Logs) _before = (AppSettings.FilePath, RunLog.LogDirectory);

    public virtual void Dispose()
    {
        Phrase.Language = Language.English;
        (AppSettings.FilePath, RunLog.LogDirectory) = _before;
    }

    private static TestGame Game() => new(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });

    private static string ListPath => Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json");

    // As if the last Apply was then.
    private static void SetDate(JsonNode? value)
    {
        var list = JsonNode.Parse(File.ReadAllText(ListPath))!;
        list["lastAppliedUtc"] = value;
        File.WriteAllText(ListPath, list.ToJsonString());
    }

    private static async Task<MainWindowViewModel> Open(TestGame game)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
        await window.InstallCheck;
        return window;
    }

    [Fact]
    public void An_Apply_is_dated_and_a_Restore_ends_it() // LR-3
    {
        using var game = Game();
        var before = DateTime.UtcNow;
        game.Apply(Append("1", A));
        Assert.InRange(game.Backup!.LastApplied!.Value, before, DateTime.UtcNow);
        Assert.Equal(DateTimeKind.Utc, game.Backup!.LastApplied!.Value.Kind);

        SetDate("2026-08-01T10:00:00.0000000Z");
        game.Apply(Append("1", A)); // changes no file, but it is an Apply
        Assert.True(game.Backup!.LastApplied >= before);

        game.Restore();
        Assert.Null(game.Backup?.LastApplied);
    }

    [Fact]
    public void A_Restore_that_leaves_files_patched_ends_it_too() // LR-3
    {
        using var game = Game();
        game.Apply(Append("1", A));
        game.Backup!.DeleteOriginals();
        Assert.NotNull(game.Backup!.LastApplied); // Delete backup leaves the patches in the game

        game.Restore();

        Assert.Equal((1, null), (game.Backup!.LostCount, game.Backup.LastApplied));
    }

    [Theory]
    [InlineData(PatchStage.Writing)]
    [InlineData(PatchStage.Saving)]
    public void An_Apply_that_did_not_end_keeps_the_date_before(object stage) // LR-3
    {
        using var game = Game();
        game.Apply(Append("1", A));
        SetDate("2026-08-01T10:00:00.0000000Z");
        Assert.Throws<CrashException>(() => game.Apply(new CrashAt((PatchStage)stage), Append("2", A, B)));
        Assert.Equal(new DateTime(2026, 8, 1, 10, 0, 0, DateTimeKind.Utc), game.Backup!.LastApplied);
    }

    [Fact]
    public void A_missing_or_wrong_date_is_only_not_known()
    {
        using var game = Game();
        game.Apply(Append("1", A));
        foreach (var text in (string?[])[null, "", "last week", "2026-99-01T10:00:00.0000000Z"])
        {
            SetDate(text);
            var backup = game.Backup!;
            Assert.Equal((null, 1, BackupRepair.None), (backup.LastApplied, backup.PatchedCount, backup.Repair));
        }
    }

    [Fact]
    public void Each_install_has_its_own() // LR-3
    {
        using var first = Game();
        first.Apply(Append("1", A));
        SetDate("2026-08-01T10:00:00.0000000Z");
        using var second = Beside(first, new Dictionary<string, byte[]> { [A] = Text("a") });
        second.Apply(Append("1", A));
        Assert.Equal(2026_08_01, first.Backup!.LastApplied is { } d ? d.Year * 10000 + d.Month * 100 + d.Day : 0);
        Assert.True(second.Backup!.LastApplied > first.Backup!.LastApplied);
    }

    [Fact]
    public async Task The_menu_says_it_after_a_restart_in_both_languages() // LR-4
    {
        using var game = Game();
        Assert.Null((await Open(game)).LastAppliedText);
        game.Apply(Append("1", A));
        SetDate("2026-08-03T12:00:00.0000000Z");

        var window = await Open(game);
        Assert.Equal("Last applied: 3 Aug 2026", window.LastAppliedText);
        window.IsVietnamese = true;
        Assert.Equal("Áp dụng lần cuối: 03/08/2026", window.LastAppliedText);
        window.IsVietnamese = false;

        game.Restore();
        Assert.Null((await Open(game)).LastAppliedText);
    }
}
