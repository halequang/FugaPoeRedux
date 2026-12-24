using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>What the app says about the game's own error. The NF rules are in docs/product/logs-and-crashes.md.</summary>
public class NamedFileTests
{
    private const string Fog = "metadata/effects/environment/league_affliction/fogattachment.ao", Stats = "metadata/statdescriptions/stat_descriptions.csd",
        Other = "metadata/other.ot", Spaced = "metadata/effects/atlas of worlds/x.ao";

    private const string FogError = "\"Metadata/Effects/Environment/League_Affliction/fogAttachment.ao\": Error: Wrong version number"; // #28

    private static Dictionary<string, byte[]> Files() => new() { [Fog] = Text("x"), [Stats] = Text("x"), [Other] = Text("x"), [Spaced] = Text("x") };

    private static TextPatch Patch(string id, params string[] paths) => new(id, text => text + "!" + id, paths);

    private static string PatchesFile => Path.Combine(BackupStore.BackupDirectory, "poe1.patched-by.json");

    [Theory]
    [InlineData(FogError, Fog)] // #28
    [InlineData("File not found: Metadata/StatDescriptions/minion_skill_stat_descriptions.txt", "metadata/statdescriptions/minion_skill_stat_descriptions.txt")] // #59
    [InlineData("\"Metadata/StatDescriptions/stat_descriptions.csd\": Stat does not exist in Stats table: brequel_currency_fruit_mutated_currency_chance_+%", Stats)] // #59
    [InlineData("\"Data/StatDescriptions/stat_descriptions.csd\": Stat does not exist in Stats table: local_maximum_sockets_+", "data/statdescriptions/stat_descriptions.csd")] // #68
    [InlineData("Datei nicht gefunden METADATA\\\\Other.ot.", Other)]
    [InlineData("Không tìm thấy tệp:\r\n  “Metadata\\Effects\\Atlas Of Worlds\\y.ao”", "metadata/effects/atlas of worlds/y.ao")]
    [InlineData("(Metadata/Other.ot)", Other)]
    [InlineData("The game crashed and/or stopped. Version 3.27/1.5", null)]
    [InlineData("fogAttachment.ao", null)]
    [InlineData("", null)]
    public void The_file_name_is_found_in_the_text(string text, string? file) => // NF-2
        Assert.Equal(file, GameError.Read(text, null).File);

    private static GameError Read(TestGame game, string text) => GameError.Read(text, game.Backup);

    [Fact]
    public void Each_file_knows_the_patches_that_changed_it() // NF-3, NF-4
    {
        using var game = new TestGame(Files());
        game.Apply(Patch("delirium", Fog), Patch("effects", Stats, Spaced), Patch("particles", Stats), new TextPatch("idle", _ => null, Fog));

        Assert.Equal((true, "delirium"), (Read(game, FogError).IsPatched, Assert.Single(Read(game, FogError).Patches)));
        Assert.Equal(["effects", "particles"], Read(game, Stats).Patches);
        Assert.Equal(["effects"], Read(game, "not found " + Spaced + " in the index").Patches); // spaces without quotes
        Assert.Equal((Other, false), (Read(game, Other).File, Read(game, Other).IsPatched));
        // The patched one goes first, and a longer name is another file.
        Assert.Equal(Fog, Read(game, $"{Other} {Fog}").File);
        Assert.False(Read(game, Fog + "c").IsPatched);
        Assert.False(Read(game, "art/" + Fog).IsPatched);
    }

    [Fact]
    public void An_apply_replaces_what_was_known() // NF-3
    {
        using var game = new TestGame(Files());
        game.Apply(Patch("delirium", Fog), Patch("effects", Stats));
        game.Apply(Patch("effects", Stats), Patch("particles", Stats));

        Assert.False(Read(game, Fog).IsPatched);
        Assert.Equal(["effects", "particles"], Read(game, Stats).Patches);

        // Also when no file has to be written.
        game.Apply(Patch("effects", Stats), Patch("particles", Stats));
        Assert.Equal(["effects", "particles"], Read(game, Stats).Patches);
    }

    [Fact]
    public void Added_files_are_known_too()
    {
        using var game = new TestGame(Files());
        game.Apply(new ObjectPatch("Metadata/PoeRedux/Thing", "x"));

        Assert.Equal(["object"], Read(game, "Metadata/PoeRedux/Thing.ot").Patches);
        Assert.Equal((true, 0), (Read(game, InstallMark.Path).IsPatched, Read(game, InstallMark.Path).Patches.Count));
    }

    [Fact]
    public void Nothing_is_guessed_after_an_older_version() // NF-4
    {
        using var game = new TestGame(Files());
        game.Apply(Patch("delirium", Fog));
        var old = File.ReadAllText(PatchesFile);

        // It has no such file.
        File.Delete(PatchesFile);
        Assert.Equal((true, 0), (Read(game, Fog).IsPatched, Read(game, Fog).Patches.Count));

        // It leaves one from before, and applied something else since.
        game.Apply(Patch("effects", Fog));
        File.WriteAllText(PatchesFile, old);
        Assert.Equal((true, 0), (Read(game, Fog).IsPatched, Read(game, Fog).Patches.Count));

        File.WriteAllText(PatchesFile, "{ damaged");
        Assert.Equal((true, 0), (Read(game, Fog).IsPatched, Read(game, Fog).Patches.Count));
    }

    [Fact]
    public void A_crash_before_the_end_leaves_nothing_wrong() // NF-3
    {
        using var game = new TestGame(Files());
        game.Apply(Patch("delirium", Fog));
        Assert.Throws<CrashException>(() => game.Apply(new CrashAt(PatchStage.Saving), Patch("effects", Fog)));

        // The game still has what Delirium wrote, and the list knows both.
        Assert.Equal(["delirium"], Read(game, Fog).Patches);
        game.Apply(Patch("effects", Fog));
        Assert.Equal(["effects"], Read(game, Fog).Patches);
    }

    [Fact]
    public void An_apply_works_when_it_cannot_be_saved()
    {
        using var game = new TestGame(Files());
        Directory.CreateDirectory(PatchesFile); // a folder in its place

        game.Apply(Patch("delirium", Fog));

        Assert.Equal("x!delirium", game.ReadText(Fog));
        Assert.True(Read(game, Fog).IsPatched);
    }

    [Fact]
    public void Restore_deletes_it()
    {
        using var game = new TestGame(Files());
        game.Apply(Patch("delirium", Fog));
        Assert.True(File.Exists(PatchesFile));

        game.Restore();

        Assert.False(File.Exists(PatchesFile));
        Assert.False(Read(game, Fog).IsPatched);
    }

    private static async Task<MainWindowViewModel> Open(TestGame game, params string[] on)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = [.. on];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null,
            catalog: _ => [Patch("delirium", Fog), Patch("effects", Stats), Patch("particles", Stats), Patch("light", Stats)]);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        return window;
    }

    private static string Ask(MainWindowViewModel window, string text)
    {
        window.ErrorText = text;
        window.ReadErrorCommand.Execute(null);
        return window.ErrorHelp;
    }

    [Fact]
    public async Task The_window_asks_first_and_then_searches_as_before() // NF-1
    {
        using var game = new TestGame(Files());
        var window = await Open(game, "delirium");
        Assert.True(window.OffersHelp);

        window.AskForErrorCommand.Execute(null);
        Assert.Equal((true, false, false), (window.AsksForError, window.OffersHelp, window.IsSearching));
        Assert.Equal("Did the game show an error? Type or paste its text here.", window.ErrorHelp);
        Assert.False(window.ReadErrorCommand.CanExecute(null));

        window.StartSearchCommand.Execute(null);
        Assert.Equal((false, true), (window.AsksForError, window.IsSearching));
    }

    [Fact]
    public async Task The_answers_say_what_to_do() // NF-4, NF-5, NF-8
    {
        using var game = new TestGame(Files());
        var window = await Open(game, "delirium", "effects", "particles", "light");
        window.AskForErrorCommand.Execute(null);

        // As the running game does. Unix lets others read it anyway, so there a missing file shows that it is not opened.
        var away = game.IndexPath + ".away";
        File.Move(game.IndexPath, away);
        Assert.Equal("delirium changed this file. Verify the game files, then apply again. If the error comes back, leave delirium off.", Ask(window, FogError));
        Assert.Equal(Fog, window.ErrorTitle);
        // In the order of the window.
        Assert.Equal("light, particles and effects changed this file. Verify the game files, then apply again. If the error comes back, search for the patch.", Ask(window, Stats));
        Assert.Null(window.LeaveErrorText);
        Assert.Equal("PoeRedux did not change this file. Another patched file can still be the cause: search for the patch.", Ask(window, Other));
        Assert.Equal("No file name found. Copy the whole text of the error, or search for the patch.", Ask(window, "It crashed"));
        File.Delete(PatchesFile);
        Assert.Equal("PoeRedux changed this file. Verify the game files, then apply again.", Ask(window, FogError));
        File.Move(away, game.IndexPath);

        // Another text is another question.
        window.ErrorText = "x";
        Assert.False(window.HasErrorAnswer);
    }

    [Fact]
    public async Task Leaving_the_patch_off_only_changes_the_switch() // NF-6
    {
        using var game = new TestGame(Files());
        var window = await Open(game, "delirium", "effects");
        var delirium = window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "delirium");
        window.AskForErrorCommand.Execute(null);
        Ask(window, FogError);
        var before = game.Snapshot();

        Assert.Equal("Leave delirium off", window.LeaveErrorText);
        window.LeaveErrorPatchCommand.Execute(null);
        Assert.Equal((false, "Undo", true), (delirium.IsSelected, window.LeaveErrorText, window.ApplyHighlighted));
        window.LeaveErrorPatchCommand.Execute(null);
        Assert.Equal((true, "Leave delirium off", false), (delirium.IsSelected, window.LeaveErrorText, window.ApplyHighlighted));
        Assert.Equal(before, game.Snapshot());

        // Turned off by hand, there is nothing to offer.
        delirium.IsSelected = false;
        Assert.Null(window.LeaveErrorText);
    }

    [Fact]
    public async Task The_report_has_the_error_and_the_answer() // NF-7
    {
        using var game = new TestGame(Files());
        var window = await Open(game, "delirium");
        Assert.DoesNotContain("The game's error", window.MakeReport());
        window.AskForErrorCommand.Execute(null);
        Ask(window, FogError);
        window.CloseErrorCommand.Execute(null);

        var report = window.MakeReport();
        Assert.Contains(FogError, report);
        Assert.Contains("The app says about it: delirium changed this file.", report);

        // The window follows the language and the report does not (LG-6).
        try
        {
            window.IsVietnamese = true;
            Assert.StartsWith("Mục delirium đã sửa tệp này.", window.ErrorHelp);
            Assert.Equal(report, window.MakeReport());
        }
        finally { Phrase.Language = Language.English; }

        // It was about the other game's files.
        window.IsPoe2 = true;
        Assert.DoesNotContain("The game's error", window.MakeReport());
    }

    [Fact]
    public async Task A_run_closes_the_panel_and_keeps_the_text()
    {
        using var game = new TestGame(Files());
        var window = await Open(game, "delirium");
        window.AskForErrorCommand.Execute(null);
        Ask(window, FogError);

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Equal((false, FogError), (window.AsksForError, window.ErrorText));
        window.AskForErrorCommand.Execute(null);
        Assert.False(window.HasErrorAnswer);
    }
}
