using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The color sets of Color Mods. The CC rules are in docs/product/requirements.md.</summary>
public class ClearColorsTests
{
    // What a color becomes for each form of color blindness at full strength, in linear RGB (Machado and others, 2009).
    private static readonly Dictionary<string, double[][]> Sights = new()
    {
        ["normal"] = [[1, 0, 0], [0, 1, 0], [0, 0, 1]],
        ["protanopia"] = [[0.152286, 1.052583, -0.204868], [0.114503, 0.786281, 0.099216], [-0.003882, -0.048116, 1.051998]],
        ["deuteranopia"] = [[0.367322, 0.860646, -0.227968], [0.280085, 0.672501, 0.047413], [-0.011820, 0.042940, 0.968881]],
        ["tritanopia"] = [[1.255528, -0.076749, -0.178779], [-0.078411, 0.930809, 0.147602], [0.004733, 0.691367, 0.303900]],
    };

    public static TheoryData<string> AllSights => [.. Sights.Keys];

    private static double Difference(Rgb a, Rgb b, string sight)
    {
        double[] See(Rgb color) => [.. Sights[sight].Select(row => row.Zip(ColorSight.Linear(color), (m, v) => m * v).Sum())];
        return ColorSight.Difference(See(a), See(b));
    }

    [Theory, MemberData(nameof(AllSights))]
    public void Everyone_can_tell_the_clear_colors_apart(string sight) // CC-2
    {
        var colors = ModColorGroup.CreateDefaults().Select(g => g.ClearColor).Append(ColorSight.GameBlue).ToList();
        for (var i = 0; i < colors.Count; i++)
            for (var j = i + 1; j < colors.Count; j++)
                Assert.True(Difference(colors[i], colors[j], sight) >= ColorSight.Close, $"{colors[i]} and {colors[j]}");
    }

    [Fact]
    public void The_clear_colors_can_be_read_on_black() => // CC-3
        Assert.All(ModColorGroup.CreateDefaults(), g => Assert.True(ColorSight.ContrastOnBlack(g.ClearColor) >= 4.5, g.Id));

    [Fact]
    public void The_numbers_are_those_of_the_analysis()
    {
        var groups = ModColorGroup.CreateDefaults().ToDictionary(g => g.Id, g => g.DefaultColor);
        Assert.Equal(75.9, ColorSight.Difference(groups["Annoying"], groups["Good"]), 0.05);
        Assert.Equal(2.3, Difference(groups["Annoying"], groups["Good"], "protanopia"), 0.05);
        Assert.Equal(4.1, ColorSight.ContrastOnBlack(groups["Dangerous"]), 0.05);
    }

    private static ColorModsViewModel Panel(JsonObject? settings = null, PoeGame game = PoeGame.PoE2)
    {
        var patch = new ColorMods(game);
        if (settings is not null)
            patch.LoadSettings(settings);
        return new ColorModsViewModel(patch);
    }

    private static Rgb[] Colors(ColorModsViewModel panel) => [.. panel.Patch.Groups.Select(g => g.Color)];

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void One_click_sets_all_five_and_they_are_saved(PoeGame game) // CC-1
    {
        var panel = Panel(game: game);
        Assert.True(panel.IsStandard);
        var changes = 0;
        panel.Changed += (_, _) => changes++;

        panel.IsClear = true;

        Assert.Equal(1, changes);
        Assert.Equal(panel.Patch.Groups.Select(g => g.ClearColor), Colors(panel));
        Assert.Equal(panel.Patch.Groups.Select(g => Avalonia.Media.Color.FromRgb(g.Color.R, g.Color.G, g.Color.B)), panel.Groups.Select(g => g.Color));
        Assert.True(Panel(panel.Patch.SaveSettings()!, game).IsClear);

        panel.IsStandard = true;
        Assert.Null(panel.Patch.SaveSettings());
    }

    [Fact]
    public void Own_colors_stay_until_a_click_and_come_back_with_one() // CC-5
    {
        Assert.False(Panel().CanOwn);
        var panel = Panel(new JsonObject { ["groups"] = new JsonObject { ["Good"] = "#102030" } });
        Assert.True(panel.IsOwn);
        var own = Colors(panel);

        panel.IsClear = true;
        panel.IsStandard = true;
        Assert.False(panel.IsOwn);
        panel.IsOwn = true;
        Assert.Equal(own, Colors(panel));

        panel.ResetCommand.Execute(null);
        Assert.True(panel.IsStandard);
        panel.IsOwn = true;
        Assert.Equal(own, Colors(panel));
    }

    [Fact]
    public void Two_colors_that_are_close_are_named_and_allowed() // CC-4
    {
        var panel = Panel();
        Assert.Null(panel.CloseColors);
        panel.IsClear = true;
        Assert.Null(panel.CloseColors);

        panel.Groups[1].Color = panel.Groups[2].Color;
        panel.Groups[4].Color = Avalonia.Media.Color.Parse("#8888F0");

        Assert.Equal("Hard to tell apart: Annoying and Good, Neutral and the game's own blue.", panel.CloseColors);
        Assert.True(panel.IsOwn);
    }
}
