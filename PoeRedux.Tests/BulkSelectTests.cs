using Avalonia.Media;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Actions for all shown rows. The BS rules are in docs/product/requirements.md.</summary>
public sealed class BulkSelectTests
{
    private const string Dangerous = ModColorDefaults.Dangerous, Neutral = ModColorDefaults.Neutral;

    /// <summary>300 lines, 14 of them with "boss". Two of those have a choice of their own.</summary>
    private static (ColorMods Patch, ColorModsViewModel Panel) Lines()
    {
        var patch = new ColorMods(PoeGame.PoE1);
        patch.Choices["line0"] = new ModLineChoice(true, patch.Groups[^1].Id);
        patch.Choices["line1"] = new ModLineChoice(false, patch.Groups[^1].Id);
        var panel = new ColorModsViewModel(patch);
        panel.ShowLines(Enumerable.Range(0, 300).Select(i => new ModLine("line" + i, i < 14 ? $"Boss {i}" : $"Other {i}", i % 2 == 0 ? "A" : "B")));
        return (patch, panel);
    }

    private static Dictionary<string, ModLineChoice> Choices(ColorMods patch) => new(patch.Choices);

    private static ModGroupViewModel Group(ColorModsViewModel panel, string id) => panel.Groups.Single(g => g.Id == id);

    [Fact]
    public void Moving_the_shown_lines_changes_only_them_and_can_be_undone() // BS-1 to BS-4
    {
        var (patch, panel) = Lines();
        var before = Choices(patch);
        panel.Search = "boss";
        Assert.Equal("Turn on 14 shown", panel.TurnOnText);
        var told = 0;
        panel.Changed += (_, _) => told++;

        panel.MoveShownCommand.Execute(Group(panel, Dangerous));

        Assert.Equal(1, told); // one change, not 14
        Assert.All(panel.Lines, (line, i) => Assert.Equal(i < 14 ? new ModLineChoice(true, Dangerous) : new ModLineChoice(false, Neutral), patch.ChoiceFor(line.Key)));
        Assert.Equal(before.Count + 12, patch.Choices.Count);

        panel.UndoBulkCommand.Execute(null);

        Assert.Equal(before, Choices(patch));
        Assert.False(panel.CanUndoBulk);
    }

    [Fact]
    public void Lines_keep_their_group_when_they_are_switched() // BS-1
    {
        var (patch, panel) = Lines();
        panel.Search = "boss";

        panel.TurnOnShownCommand.Execute(null);
        Assert.Equal(new ModLineChoice(true, patch.Groups[^1].Id), patch.ChoiceFor("line1"));
        Assert.Equal(14, panel.ColoredLines);
        Assert.False(panel.TurnOnShownCommand.CanExecute(null));

        panel.TurnOffShownCommand.Execute(null);
        Assert.Equal(new ModLineChoice(false, patch.Groups[^1].Id), patch.ChoiceFor("line1"));
        Assert.False(panel.TurnOffShownCommand.CanExecute(null));
    }

    [Fact]
    public void Undo_stays_when_the_filter_empties_the_list() // BS-4, BS-5
    {
        var (_, panel) = Lines();
        panel.Filter = LineFilter.Colored;
        Assert.Equal("Turn on 1 shown", panel.TurnOnText);

        panel.TurnOffShownCommand.Execute(null);

        Assert.Empty(panel.Categories);
        Assert.Equal((false, false, false, true), (panel.TurnOnShownCommand.CanExecute(null), panel.TurnOffShownCommand.CanExecute(null), panel.HasShown, panel.CanUndoBulk));
        panel.MoveShownCommand.Execute(panel.Groups[0]); // does nothing, and keeps the undo
        panel.UndoBulkCommand.Execute(null);
        Assert.Single(panel.Categories);
    }

    [Fact]
    public void Every_other_change_ends_the_undo_but_a_search_does_not() // BS-4
    {
        var (_, panel) = Lines();
        Action[] changes =
        [
            () => panel.Lines[20].IsOn = !panel.Lines[20].IsOn,
            () => panel.Lines[20].Group = panel.Lines[20].Group == panel.Groups[0] ? panel.Groups[1] : panel.Groups[0],
            () => panel.Groups[0].Color = Colors.White,
            () => panel.ResetCommand.Execute(null),
            panel.ShowGone, // an Apply
        ];
        foreach (var change in changes)
        {
            panel.Search = "boss";
            panel.MoveShownCommand.Execute(panel.Groups[1]);
            panel.Search = "";
            Assert.True(panel.CanUndoBulk);

            change();

            Assert.False(panel.CanUndoBulk);
        }
    }

    [Fact]
    public async Task Unique_items_do_the_same() // BS-1, BS-3 to BS-5
    {
        using var game = new TestGame(MissingUniquesTests.Files());
        var patch = new UniqueItems(PoeGame.PoE1);
        patch.Selected.UnionWith(["Mageblood", "Gone"]);
        var panel = new UniqueItemsViewModel(patch, new IconCatalog(PoeGame.PoE1));
        Assert.False(panel.HasShown);
        await panel.LoadAsync(game.IndexPath);
        Assert.Equal("Turn on 3 shown", panel.TurnOnText);

        panel.ItemSearch = "head";
        panel.TurnOnShownCommand.Execute(null);
        Assert.Equal(["Gone", "Headhunter", "Mageblood"], patch.Selected.Order());
        panel.UndoBulkCommand.Execute(null);
        Assert.Equal(["Gone", "Mageblood"], patch.Selected.Order());

        panel.ItemSearch = "";
        panel.Filter = UniqueFilter.Selected;
        panel.TurnOffShownCommand.Execute(null);
        Assert.Empty(panel.Choices);
        Assert.Empty(patch.Selected);
        Assert.Null(panel.MissingText);
        Assert.True(panel.CanUndoBulk);
        panel.UndoBulkCommand.Execute(null);
        Assert.Equal(["Gone", "Mageblood"], patch.Selected.Order());

        panel.TurnOffShownCommand.Execute(null);
        panel.ShowGone(); // an Apply
        Assert.False(panel.CanUndoBulk);
    }
}
