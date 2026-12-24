using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>One icon for all uniques. The OI rules are in docs/product/requirements.md.</summary>
public sealed class OneUniqueIconTests
{
    private static readonly string[] Ten = [.. Enumerable.Range(0, 10).Select(i => "Unique " + i)];

    private static (UniqueItems Patch, UniqueItemsViewModel Panel) Open()
    {
        var patch = new UniqueItems(PoeGame.PoE1);
        return (patch, new UniqueItemsViewModel(patch, new IconCatalog(PoeGame.PoE1)));
    }

    private static void Pick(IconPickerViewModel picker, string icon) => picker.PickCommand.Execute(new IconViewModel(icon, null, false));

    private static UniqueRow Row(UniqueItems patch, string name) =>
        new(new UniqueChoice(name, [1], false), Phrase.Empty, patch, new IconCatalog(PoeGame.PoE1), () => { }, () => { });

    private static string[] Icons(UniqueItems patch) => [.. Ten.Select(patch.IconOf)];

    [Fact]
    public void The_icon_for_all_changes_nine_of_ten() // OI-1, OI-2
    {
        var (patch, panel) = Open();
        patch.SetIcon(Ten[3], "StarRed");
        var told = 0;
        panel.Changed += (_, _) => told++;

        Pick(panel.SharedIcon, "StarBlue");

        Assert.Equal(1, told);
        Assert.Equal("StarBlue", panel.SharedIcon.Name);
        Assert.Equal(Ten.Select((_, i) => i == 3 ? "StarRed" : "StarBlue"), Icons(patch));
        Assert.Equal((true, "1 has its own"), (panel.HasOwnIcons, panel.OwnIconsText));
    }

    [Fact]
    public void An_icon_chosen_by_hand_stays_also_when_it_was_the_shared_one() // OI-3
    {
        var (patch, _) = Open();
        patch.Icon = "StarBlue";
        Pick(Row(patch, Ten[0]).Icon, "StarBlue");

        // Also after the app was closed.
        var saved = patch.SaveSettings()!.ToJsonString();
        var (again, panel) = Open();
        again.LoadSettings(JsonNode.Parse(saved)!.AsObject());
        Pick(panel.SharedIcon, "StarRed");

        Assert.Equal("StarBlue", again.IconOf(Ten[0]));
        Assert.Equal("StarRed", again.IconOf(Ten[1]));
    }

    [Fact]
    public void One_unique_can_follow_the_icon_for_all_again()
    {
        var (patch, _) = Open();
        var picker = Row(patch, Ten[0]).Icon;
        Assert.False(picker.CanFollow);
        Pick(picker, "StarRed");
        Assert.True(picker.CanFollow);

        picker.FollowCommand.Execute(null);

        Assert.False(picker.CanFollow);
        Assert.Equal(patch.Icon, picker.Name);
        Assert.Null(patch.SaveSettings());
    }

    [Fact]
    public void Use_for_all_can_be_undone_until_another_change() // OI-2
    {
        var (patch, panel) = Open();
        patch.SetIcon(Ten[0], "StarRed");
        patch.SetIcon(Ten[1], patch.Icon);
        var before = patch.SaveSettings()!.ToJsonString();

        panel.UseForAllCommand.Execute(null);
        Assert.All(Icons(patch), icon => Assert.Equal(patch.Icon, icon));
        Assert.Equal((false, true), (panel.HasOwnIcons, panel.CanUndoBulk));

        panel.UndoBulkCommand.Execute(null);
        Assert.Equal(before, patch.SaveSettings()!.ToJsonString());
        Assert.Equal("2 have their own", panel.OwnIconsText);

        panel.UseForAllCommand.Execute(null);
        Pick(panel.SharedIcon, "StarBlue");
        Assert.False(panel.CanUndoBulk);
    }

    [Fact]
    public void Reset_brings_back_the_icon_for_all_and_can_be_undone()
    {
        var (patch, panel) = Open();
        var first = patch.Icon;
        Pick(panel.SharedIcon, "StarBlue");
        patch.SetIcon(Ten[0], "StarRed");

        panel.ResetCommand.Execute(null);
        Assert.Equal((first, false), (panel.SharedIcon.Name, panel.HasOwnIcons));

        panel.ResetCommand.Execute(null);
        Assert.Equal(("StarBlue", true, "StarRed"), (panel.SharedIcon.Name, panel.HasOwnIcons, patch.IconOf(Ten[0])));
    }

    [Theory] // OI-4: as 1.2.4 wrote them
    [InlineData("""{"items":["Unique 0"]}""", "QuestObject", "QuestObject")]
    [InlineData("""{"icon":"StarBlue","itemIcons":{"Unique 0":"StarRed"},"items":["Unique 0"]}""", "StarRed", "StarBlue")]
    public void Settings_of_1_2_4_load_and_save_unchanged(string saved, string first, string others)
    {
        var (patch, _) = Open();
        patch.LoadSettings(JsonNode.Parse(saved)!.AsObject());
        Assert.Equal((first, others), (patch.IconOf(Ten[0]), patch.IconOf(Ten[1])));
        Assert.Equal(saved, patch.SaveSettings()!.ToJsonString());
    }
}
