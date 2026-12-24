using LibBundle3.Nodes;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>The status bar when a result does not fit, and Details. The FR rules are in docs/product/requirements.md.</summary>
public sealed class FullResultTests
{
    private sealed class Named(string name) : IPatch
    {
        public string Id => name.ToLowerInvariant();
        public string Name => name;
        public string Description => name;
        public void Collect(DirectoryNode root, PatchPlan plan) { }
    }

    private static Notice FourKinds()
    {
        var environment = new EnvironmentLayers();
        environment.Parts.Begin(Enumerable.Range(1, 8).Select(i => ($"p{i}", $"Part {i}")));
        IPatch bad = new Named("Bad"), lost = new Named("Lost");
        return MainWindowViewModel.AppliedNotice([new Named("Good"), environment, bad, lost, new UniqueItems(PoeGame.PoE1)],
            new PatchResult(9, 7, 2, 0, 0, [lost], Failed: [new FailedPatch(bad, new InvalidDataException("Unsupported layout."))]));
    }

    [Fact]
    public void The_short_text_says_what_was_done_and_how_much_to_look_at() // FR-2
    {
        var notice = FourKinds();
        Assert.Equal("Applied 2 of 4 patches. 4 things to look at.", notice.Short);
        Assert.Equal(NoticeKind.Warning, notice.Kind);
    }

    [Fact]
    public void Details_has_a_line_for_each_thing_and_cuts_nothing() // FR-1
    {
        Assert.Equal(
        [
            "Applied 2 of 4 patches, 7 files changed, 2 restored.",
            "• Bad failed: Unsupported layout. Its changes are not in the game.",
            "• Nothing found for Lost: wrong game or outdated PoE Redux.",
            "• Environment: Part 1, Part 2, Part 3, Part 4, Part 5, Part 6, Part 7 and Part 8 found nothing.",
            "• Unique Items has nothing chosen.",
        ], FourKinds().Details.English.Split(Environment.NewLine));
        Assert.Contains("Part 6 and 2 more found nothing", FourKinds().Text); // the paragraph is still cut
    }

    [Fact]
    public void Every_failed_patch_has_its_line() // FR-1
    {
        var patches = Enumerable.Range(1, 4).Select(i => (IPatch)new Named("P" + i)).ToList();
        var notice = MainWindowViewModel.AppliedNotice(patches,
            new PatchResult(0, 0, 0, 0, 0, [], Failed: [.. patches.Select(p => new FailedPatch(p, new InvalidDataException("No.")))]));

        Assert.Equal("Applied 0 of 4 patches. 4 things to look at.", notice.Short);
        Assert.Equal("Applied 0 of 4 patches, 0 files changed. P1 failed: No. P2 failed: No. 2 patches more failed: the log has the details. Their changes are not in the game", notice.Text);
        Assert.All(patches, p => Assert.Contains($"• {p.Name} failed: No. Its changes are not in the game.", notice.Details));
    }

    [Theory]
    [InlineData("Applied 3 patches, 5 files changed", "Applied 3 patches, 5 files changed")]
    [InlineData("A game file is missing or damaged. Verify the game files in your launcher, then retry.", "A game file is missing or damaged.")] // FR-6
    [InlineData("Error: v1.2.4 broke\r\nand more. The end.", "Error: v1.2.4 broke")]
    public void Other_texts_are_cut_after_the_first_sentence(string text, string expected) =>
        Assert.Equal(expected, new Notice(NoticeKind.Error, Phrase.Raw(text)).Short);

    private static MainWindowViewModel Open(TestGame game)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false);
    }

    private static TestGame Game() => new(new Dictionary<string, byte[]> { ["metadata/a.ot"] = Text("a") });

    [Fact]
    public async Task The_window_shows_the_short_text_only_when_the_whole_one_does_not_fit() // FR-1
    {
        using var game = Game();
        var window = Open(game);
        await window.InstallCheck;
        window.Notice = FourKinds();
        Assert.Equal((window.StatusText, false), (window.ShownStatus, window.HasDetails));

        window.StatusFits = false;

        Assert.Equal(("Applied 2 of 4 patches. 4 things to look at.", true), (window.ShownStatus, window.HasDetails));
        Assert.Equal(FourKinds().Details, window.DetailsText);
        window.IsBusy = true;
        window.Stage = Phrase.Raw("Writing");
        Assert.Equal(("Writing", false), (window.ShownStatus, window.HasDetails));
    }

    [Fact]
    public async Task A_result_stays_until_the_next_run_of_its_game() // FR-4
    {
        using var game = Game();
        var window = Open(game);
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        var result = window.Notice!;
        Assert.StartsWith("Applied 0 of 1 patch,", result.Text);

        window.IsPoe2 = true;
        Assert.Null(window.Notice);
        Assert.DoesNotContain("Applied", window.DetailsText);
        window.IsPoe1 = true;
        await window.InstallCheck;
        Assert.Same(result, window.Notice);

        // Another notice takes the bar, and Details still has the result.
        window.Notice = new Notice(NoticeKind.Warning, Phrase.Raw("Something newer"));
        Assert.True(window.HasDetails);
        Assert.StartsWith("Something newer", window.DetailsText);
        Assert.EndsWith("Last result: " + result.Details, window.DetailsText);

        // An error is a result too (FR-6), and takes its place.
        File.Delete(game.IndexPath);
        window.IsPoe2 = true;
        File.WriteAllText(game.IndexPath, "broken");
        window.IsPoe1 = true;
        await window.InstallCheck;
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(NoticeKind.Error, window.Notice!.Kind);
        Assert.DoesNotContain("Applied", window.DetailsText);
    }

    [Fact]
    public async Task A_result_from_before_does_not_hide_that_files_were_replaced() // FR-4
    {
        using var game = Game();
        game.Apply(TextPatch.Append("1", "metadata/a.ot"));
        var window = Open(game);
        await window.InstallCheck;
        window.Groups.SelectMany(g => g.Items).ToList().ForEach(i => i.IsSelected = false);
        await window.RestoreCommand.ExecuteAsync(null);
        var result = window.Notice!;
        Assert.StartsWith("Restored 1 file", result.Text);
        game.Apply(TextPatch.Append("1", "metadata/a.ot"));

        window.IsPoe2 = true;
        game.Install(new Dictionary<string, byte[]> { ["metadata/a.ot"] = Text("new") });
        window.IsPoe1 = true;
        await window.InstallCheck;

        Assert.StartsWith("1 patched file was replaced", window.StatusText);
        Assert.EndsWith("Last result: " + result.Details, window.DetailsText);
    }
}
