using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The count of dangerous lines on the tile of Color Mods. The CD rules are in docs/product/requirements.md.</summary>
public sealed class DangerCountTests : IDisposable
{
    public void Dispose() => Phrase.Language = Language.English;

    private static ColorModsViewModel Panel(int dangerous, int others)
    {
        var patch = new ColorMods(PoeGame.PoE2);
        patch.Choices.Clear();
        for (var i = 0; i < dangerous; i++)
            patch.Choices["d" + i] = new ModLineChoice(true, ModColorDefaults.Dangerous);
        for (var i = 0; i < others; i++)
            patch.Choices["o" + i] = new ModLineChoice(true, ModColorDefaults.Good);
        patch.Choices["off"] = new ModLineChoice(false, ModColorDefaults.Dangerous);
        return new ColorModsViewModel(patch);
    }

    private static void Read(ColorModsViewModel panel) => panel.ShowLines(panel.Patch.Choices.Keys.Select(k => new ModLine(k, "Text of " + k, "Area")).ToList());

    [Fact]
    public void The_dangerous_lines_are_counted_before_and_after_the_game_is_read() // CD-1
    {
        var panel = Panel(67, 27);
        Assert.Equal("94 lines · 67 dangerous", panel.Summary);
        Read(panel);
        Assert.Equal("94 lines · 67 dangerous", panel.Summary);
        Phrase.Language = Language.Vietnamese;
        Assert.Equal("94 dòng · 67 nguy hiểm", panel.Summary);
    }

    [Fact]
    public void Without_a_dangerous_line_the_summary_is_as_before() // CD-2
    {
        var panel = Panel(0, 94);
        Assert.Equal("94 lines", panel.Summary);
        Read(panel);
        Assert.Equal("94 lines", panel.Summary);
    }

    [Fact]
    public void The_tile_follows_each_change() // CD-1
    {
        var panel = Panel(2, 1);
        Read(panel);
        var row = new PatchItemViewModel(panel.Patch, panel);
        var told = 0;
        row.PropertyChanged += (_, e) => told += e.PropertyName == nameof(row.Summary) ? 1 : 0;

        panel.Lines.Single(l => l.Key == "d0").Group = panel.Groups.Single(g => g.Id == ModColorDefaults.Good);
        Assert.Equal(("3 lines · 1 dangerous", 1), (row.Summary, told));
        panel.Lines.Single(l => l.Key == "d1").IsOn = false;
        Assert.Equal(("2 lines", 2), (row.Summary, told));
    }

    [Fact]
    public void A_change_that_is_not_applied_keeps_its_room() // CD-3
    {
        var panel = Panel(67, 27);
        var row = new PatchItemViewModel(panel.Patch, panel) { Waits = true };
        Assert.Equal("94 lines · not applied yet", row.Summary);
        row.Waits = false;
        Assert.Equal("94 lines · 67 dangerous", row.Summary);
    }
}
