using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.ViewModels;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Taking back a Reset. The UR rules are in docs/product/requirements.md.</summary>
public class UndoResetTests
{
    private static SettingsViewModel Panel(IPatch patch, PoeGame game) => SettingsViewModel.For(patch, new IconCatalog(game));

    private static T Patch<T>(PoeGame game) where T : IPatch => PatchCatalog.Create(game).OfType<T>().Single();

    private static string? Saved(IPatch patch) => ((IPatchSettings)patch).SaveSettings()?.ToJsonString();

    /// <summary>
    /// Every patch with options, each changed away from its defaults: own colors and moved lines in Color Mods, chosen
    /// uniques with their icons, a zoom, a minimap color, a switch and a kept folder.
    /// </summary>
    private static IEnumerable<IPatch> Changed(PoeGame game)
    {
        var patches = PatchCatalog.Create(game).Where(p => p is IPatchSettings).ToList();
        foreach (var patch in patches)
        {
            switch (patch)
            {
                case ColorMods colors:
                    var line = colors.Choices.Keys.First();
                    var moved = colors.Groups.First(g => g.Id != colors.ChoiceFor(line).Group).Id;
                    colors.Groups[0].Color = new Rgb(1, 2, 3);
                    colors.Choices[line] = new ModLineChoice(!colors.ChoiceFor(line).Enabled, moved);
                    break;
                case UniqueItems uniques:
                    uniques.Selected.Add("Headhunter");
                    uniques.Selected.Add("Made Up Name");
                    uniques.SetIcon("Headhunter", "StarRed");
                    break;
                case Camera camera:
                    camera.ZoomLevel = 2.1;
                    break;
                case Minimap minimap:
                    minimap.EdgeColor = new Rgb(1, 2, 3);
                    break;
                case SwitchPatch switches:
                    var first = switches.Switches[0].Id;
                    if (!switches.Off.Remove(first))
                        switches.Off.Add(first);
                    break;
                case FolderSweepPatch folders:
                    folders.Kept.Add(folders.Root + "/test_undo");
                    break;
            }
            Assert.True(((IPatchSettings)patch).SaveSettings() is not null, patch.Id + " has options this test does not change");
        }
        return patches;
    }

    public static TheoryData<PoeGame> Games => [PoeGame.PoE1, PoeGame.PoE2];

    [Theory]
    [MemberData(nameof(Games))]
    public void Undo_brings_back_every_option(PoeGame game) // UR-1, and its Accepted when
    {
        foreach (var patch in Changed(game))
        {
            var before = Saved(patch);
            Assert.NotNull(before);
            var panel = Panel(patch, game);

            panel.ResetCommand.Execute(null);
            Assert.Null(Saved(patch));
            Assert.Equal("Undo reset", panel.ResetText);
            Assert.True(panel.CanReset);

            panel.ResetCommand.Execute(null);
            Assert.True(before == Saved(patch), $"{patch.Id}: {before} became {Saved(patch)}");
            Assert.Equal("Reset", panel.ResetText);
        }
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void A_change_after_the_reset_ends_the_undo(PoeGame game) // UR-2
    {
        var camera = Patch<Camera>(game);
        camera.ZoomLevel = 2.1;
        var panel = (CameraViewModel)Panel(camera, game);

        panel.ResetCommand.Execute(null);
        panel.Zoom = 1.5;

        Assert.Equal("Reset", panel.ResetText);
        panel.ResetCommand.Execute(null);
        Assert.Null(Saved(camera));
        Assert.Equal("Undo reset", panel.ResetText);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void Reset_is_off_at_the_defaults(PoeGame game) // UR-3
    {
        foreach (var patch in PatchCatalog.Create(game).Where(p => p is IPatchSettings))
        {
            var panel = Panel(patch, game);
            Assert.True(panel.HasSettings);
            Assert.False(panel.CanReset, patch.Id);
        }
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void Reset_turns_on_after_a_change(PoeGame game) // UR-3
    {
        var camera = Patch<Camera>(game);
        var panel = (CameraViewModel)Panel(camera, game);
        var changes = new List<string?>();
        panel.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        panel.Zoom = 2.1;
        Assert.True(panel.CanReset);
        Assert.Contains(nameof(panel.CanReset), changes);

        panel.ResetCommand.Execute(null);
        panel.ResetCommand.Execute(null);
        Assert.Equal(2.1, camera.ZoomLevel);
    }

    [Fact]
    public void A_patch_without_options_has_no_reset()
    {
        foreach (var game in new[] { PoeGame.PoE1, PoeGame.PoE2 })
        {
            foreach (var patch in PatchCatalog.Create(game).Where(p => p is not IPatchSettings))
                Assert.False(Panel(patch, game).HasSettings, patch.Id);
        }
    }

    [Fact]
    public void Undo_does_not_keep_options_the_reset_never_had() // UR-1
    {
        var game = PoeGame.PoE1;
        var uniques = Patch<UniqueItems>(game);
        uniques.Selected.Add("Headhunter");
        var panel = Panel(uniques, game);

        panel.ResetCommand.Execute(null);
        uniques.Selected.Add("Mageblood"); // changed behind the panel, as a load of game data could
        panel.ResetCommand.Execute(null);

        Assert.Equal(["Headhunter"], uniques.Selected);
    }
}
