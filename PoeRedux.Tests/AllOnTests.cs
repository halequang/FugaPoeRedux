using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The "All on" button of a column. Rule numbers are from docs/product/requirements.md.</summary>
public sealed class AllOnTests
{
    private const string BlackScreen = "black-screen";

    // The column that holds Black Screen, as the window builds it.
    private static PatchGroupViewModel Effects(PoeGame game, params string[] on)
    {
        var column = PatchCatalog.Create(game).GroupBy(PatchGroupViewModel.ColumnOf).Single(g => g.Any(p => p.Id == BlackScreen));
        return new PatchGroupViewModel("EFFECTS",
            column.Select(p => new PatchItemViewModel(p, new InfoViewModel(p)) { IsSelected = on.Contains(p.Id) }).ToList());
    }

    private static string[] On(PatchGroupViewModel group) => group.Items.Where(i => i.IsSelected).Select(i => i.Id).Order().ToArray();

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Only_black_screen_is_experimental(PoeGame game) => // AO-1
        Assert.Equal([BlackScreen], PatchCatalog.Create(game).Where(p => p.Experimental).Select(p => p.Id));

    [Fact]
    public void All_on_leaves_experimental_patches_off() // AO-2, AO-3
    {
        var group = Effects(PoeGame.PoE1);
        Assert.Equal("All on", group.AllLabel);

        group.ToggleAllCommand.Execute(null);

        Assert.Equal(["effects", "loading-screen", "mtx", "particles"], On(group));
        Assert.Equal(("All off", "4/5"), (group.AllLabel, group.Count));
    }

    [Fact]
    public void All_off_turns_experimental_patches_off_too() // AO-2
    {
        var group = Effects(PoeGame.PoE1, "effects", "loading-screen", "mtx", "particles", BlackScreen);

        group.ToggleAllCommand.Execute(null);

        Assert.Empty(On(group));
        Assert.Equal("All on", group.AllLabel);
    }

    [Fact]
    public void All_on_keeps_an_experimental_patch_the_user_turned_on() // AO-4, AO-5
    {
        var group = Effects(PoeGame.PoE1, BlackScreen);
        Assert.Equal("All on", group.AllLabel);

        group.ToggleAllCommand.Execute(null);

        Assert.Equal(5, On(group).Length);
    }
}
