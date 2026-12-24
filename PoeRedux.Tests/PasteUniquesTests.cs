using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>A pasted list of uniques. The UL rules are in docs/product/window-additions.md.</summary>
public sealed class PasteUniquesTests
{
    private static readonly string[] Known = ["Headhunter", "Kaom's Heart", "Mageblood", "Maelström Star", "One, Two", "Two", "Voltaxic Rift"];

    private static (UniqueItems Patch, UniqueItemsViewModel Panel) Open(params string[] on)
    {
        var patch = new UniqueItems(PoeGame.PoE1);
        patch.Selected.UnionWith(on);
        var panel = new UniqueItemsViewModel(patch, new IconCatalog(PoeGame.PoE1));
        panel.ShowItems(Known);
        return (patch, panel);
    }

    [Theory]
    [InlineData("Headhunter\r\nMageblood", "Headhunter|Mageblood", "")]
    [InlineData("Headhunter, Mageblood,Voltaxic Rift", "Headhunter|Mageblood|Voltaxic Rift", "")]
    [InlineData("  HEADHUNTER \t\n\n , ,\n\uFEFFmageblood", "Headhunter|Mageblood", "")]
    [InlineData("Kaom\u2019s Heart", "Kaom's Heart", "")]
    [InlineData("kaom`s heart\nKaom's Heart", "Kaom's Heart", "")]
    [InlineData("Maelstro\u0308m Star", "Maelström Star", "")] // two characters for one letter
    [InlineData("One, Two", "One, Two", "")]
    [InlineData("Mageblood, one, two, Two", "Mageblood|One, Two|Two", "")]
    [InlineData("One, Headhunter", "Headhunter", "One")]
    [InlineData("Head\nHeadhunter Belt\nhead", "", "Head|Headhunter Belt")] // only whole names
    [InlineData("", "", "")]
    public void Whole_names_are_found_however_they_are_written(string text, string found, string unknown) // UL-1, UL-2
    {
        var list = NameList.Read(text, Known);
        Assert.Equal((found, unknown), (string.Join('|', list.Found), string.Join('|', list.Unknown)));
    }

    [Fact]
    public void Three_right_names_and_a_wrong_one() // UL-3, UL-4
    {
        var (patch, panel) = Open("Two");
        var told = 0;
        panel.Changed += (_, _) => told++;

        panel.Paste("Headhunter\nMageblood\nTwo\nKaom's Heart\nHeadhuntr");

        Assert.Equal(["Headhunter", "Kaom's Heart", "Mageblood", "Two"], patch.Selected.Order());
        Assert.Equal((1, "3 turned on, 1 on already, 1 not found: Headhuntr"), (told, panel.ListNote));
        Assert.DoesNotContain("Headhuntr", patch.SaveSettings()!.ToJsonString());
        Assert.True(panel.Choices.Single(r => r.Id == "Mageblood").IsOn);

        panel.UndoBulkCommand.Execute(null);

        Assert.Equal(["Two"], patch.Selected);
        Assert.Equal((false, null), (panel.CanUndoBulk, panel.ListNote));
    }

    [Fact]
    public void A_paste_that_changes_nothing_keeps_the_undo_from_before()
    {
        var (patch, panel) = Open();
        panel.Paste("Two");
        panel.Paste("Nothing");
        Assert.Equal(("0 turned on, 1 not found: Nothing", true), (panel.ListNote, panel.CanUndoBulk));
        panel.UndoBulkCommand.Execute(null);
        Assert.Empty(patch.Selected);
    }

    [Fact]
    public void Another_change_ends_what_was_said()
    {
        var (_, panel) = Open();
        panel.Paste("Two");
        panel.Choices.First().IsOn = true;
        Assert.Equal((null, false), (panel.ListNote, panel.CanUndoBulk));
    }

    [Fact]
    public void A_copied_list_brings_the_same_choice() // UL-5
    {
        var (patch, panel) = Open("One, Two", "Kaom's Heart", "Mageblood");
        var text = panel.NamesToCopy;
        Assert.Equal(["Kaom's Heart", "Mageblood", "One, Two"], text.Split(Environment.NewLine));
        panel.Copied(true);
        Assert.Equal("3 names copied", panel.ListNote);

        panel.ResetCommand.Execute(null);
        Assert.Equal((false, null), (panel.CanCopy, panel.ListNote));
        panel.Paste(text);

        Assert.Equal(["Kaom's Heart", "Mageblood", "One, Two"], patch.Selected.Order());
    }

    [Fact]
    public async Task Without_a_list_of_items_both_are_off_and_say_why() // UL-6
    {
        using var game = new TestGame(MissingUniquesTests.Files());
        var patch = new UniqueItems(PoeGame.PoE1);
        patch.Selected.UnionWith(["Mageblood", "Gone"]);
        var panel = new UniqueItemsViewModel(patch, new IconCatalog(PoeGame.PoE1));
        const string why = "Choose the game file to load items.";
        Assert.Equal((false, false, why, why), (panel.CanPaste, panel.CanCopy, panel.PasteTip, panel.CopyTip));
        panel.Paste("Headhunter");
        Assert.DoesNotContain("Headhunter", patch.Selected);

        var told = new HashSet<string?>();
        panel.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        await panel.LoadAsync(game.IndexPath);

        Assert.Equal((true, true), (panel.CanPaste, panel.CanCopy));
        Assert.Superset(new HashSet<string?> { nameof(panel.CanPaste), nameof(panel.CanCopy), nameof(panel.PasteTip), nameof(panel.CopyTip) }, told);
        panel.Paste("headhunter\ngone"); // on, but no longer in the game
        Assert.Equal("1 turned on, 1 on already", panel.ListNote);
        await panel.LoadAsync(null);
        Assert.Equal((false, false, null), (panel.CanPaste, panel.CanCopy, panel.ListNote));
    }

    [Fact]
    public void Too_much_text_or_none_changes_nothing() // UL-6
    {
        var (patch, panel) = Open();
        panel.Paste("Two\n" + new string('x', NameList.MaxBytes));
        Assert.StartsWith("The text in the clipboard is too long", panel.ListNote);
        panel.Paste(null);
        Assert.Equal("There is no text in the clipboard.", panel.ListNote);
        Assert.Empty(patch.Selected);
    }

    [Fact]
    public void The_longest_text_that_is_allowed_is_read_at_once()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        NameList.Read(new string(',', NameList.MaxBytes), Known);
        NameList.Read(string.Concat(Enumerable.Repeat("a, b\n", NameList.MaxBytes / 5)), Known);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20); // under 1 second alone; a busy PC may be slower
    }

    [Fact]
    public void Long_and_many_unknown_names_are_cut() // UL-3
    {
        var (_, panel) = Open();
        panel.Paste(string.Join('\n', Enumerable.Range(1, 7)) + "\n");
        Assert.Equal("0 turned on, 7 not found: 1, 2, 3, 4, 5 and 2 more", panel.ListNote);
        panel.Paste(new string('x', 100));
        Assert.Equal($"0 turned on, 1 not found: {new string('x', 40)}…", panel.ListNote);
    }
}
