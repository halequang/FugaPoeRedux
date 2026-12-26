using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>The filter above the columns of Advanced. The FT rules are in docs/product/redesign-additions.md.</summary>
[Collection(SpokenTests.Window)]
public sealed class PatchFilterTests(SpokenTests.Session session)
{
    private const string Character = "metadata/characters/character.ot";

    private static TestGame Game() => new(new Dictionary<string, byte[]>
    {
        [Character] = [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("version 2\r\nPositioned\r\n{\r\n\tteam = 1\r\n}\r\n")],
    });

    private static MainWindowViewModel Open(TestGame game, params string[] on)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var settings = new AppSettings { Mode = UiMode.Advanced };
        foreach (var g in Enum.GetValues<PoeGame>())
        {
            settings.For(g).Path = game.IndexPath;
            settings.For(g).Selected = [.. on];
        }
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
    }

    private static IEnumerable<PatchItemViewModel> All(MainWindowViewModel vm) => vm.Groups.SelectMany(g => g.Items);
    private static PatchItemViewModel Row(MainWindowViewModel vm, string id) => All(vm).Single(i => i.Id == id);
    private static string[] Shown(MainWindowViewModel vm) => [.. All(vm).Where(i => i.IsShown).Select(i => i.Id)];

    [Fact]
    public async Task On_and_off_show_their_patches() // FT-1, FT-6
    {
        using var game = Game();
        var vm = Open(game, "camera", "shadow");
        await vm.InstallCheck;
        var (all, text) = (Shown(vm), vm.ApplyText);
        Assert.True(vm.ShowsAll);

        vm.ShowsOn = true;
        Assert.Equal(["camera", "shadow"], Shown(vm));
        Assert.False(vm.ShowsAll);

        vm.ShowsOff = true;
        Assert.Equal(all.Except(["camera", "shadow"]), Shown(vm));
        // Both are hidden, and Apply counts them.
        Assert.Equal((text, 2), (vm.ApplyText, vm.SelectedCount));

        vm.ShowsAll = true;
        Assert.Equal(all, Shown(vm));
        Assert.Equal(["camera", "shadow"], All(vm).Where(i => i.IsSelected).Select(i => i.Id));
    }

    [Fact]
    public async Task A_switched_patch_stays_until_the_filter_is_clicked_again() // FT-3
    {
        using var game = Game();
        var vm = Open(game, "camera", "shadow");
        await vm.InstallCheck;
        vm.ShowsOn = true;

        Row(vm, "camera").IsSelected = false;
        Assert.Equal(["camera", "shadow"], Shown(vm));
        Row(vm, "camera").IsSelected = true;
        Row(vm, "camera").IsSelected = false;
        vm.FilterCommand.Execute(PatchFilter.On);
        Assert.Equal(["shadow"], Shown(vm));
    }

    [Fact]
    public async Task What_matches_later_comes_in() // FT-3
    {
        using var game = Game();
        var vm = Open(game, "shadow");
        await vm.InstallCheck;
        vm.ShowsOn = true;
        vm.IsBalanced = true;
        var on = All(vm).Where(i => i.IsSelected).Select(i => i.Id).ToArray();
        Assert.True(on.Length > 1);
        Assert.Equal(on, Shown(vm).Intersect(on));
        // The settings of a patch that is opened from elsewhere are not beside a list without it.
        vm.ShowsOn = true;
        vm.Current = Row(vm, "black-screen");
        Assert.Contains("black-screen", Shown(vm));
    }

    [Fact]
    public async Task All_on_is_off_while_the_column_hides_a_patch() // FT-4
    {
        using var game = Game();
        var vm = Open(game, "camera");
        await vm.InstallCheck;
        Assert.All(vm.Groups, g => Assert.True(g.ToggleAllCommand.CanExecute(null) && g.AllTip is null && !g.IsEmpty));

        vm.ShowsOn = true;
        Assert.All(vm.Groups, g => Assert.True(!g.ToggleAllCommand.CanExecute(null) && g.AllTip is not null));
        Assert.Equal([false, true, true], vm.Groups.Select(g => g.IsEmpty));

        vm.ShowsOff = true;
        // The other columns show all of theirs.
        Assert.Equal([false, true, true], vm.Groups.Select(g => g.ToggleAllCommand.CanExecute(null)));
    }

    [Fact]
    public async Task It_is_not_saved_and_ends_with_the_game_or_mode() // FT-5
    {
        using var game = Game();
        var vm = Open(game, "camera");
        await vm.InstallCheck;
        var all = Shown(vm).Length;

        vm.ShowsOn = true;
        vm.IsBasic = true;
        vm.IsAdvanced = true;
        Assert.True(vm.ShowsAll);
        Assert.Equal(all, Shown(vm).Length);

        vm.ShowsOn = true;
        vm.SaveSettings();
        Assert.DoesNotContain("filter", File.ReadAllText(AppSettings.FilePath), StringComparison.OrdinalIgnoreCase);
        Assert.True(new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null).ShowsAll);

        var other = vm.IsPoe1;
        (vm.IsPoe1, vm.IsPoe2) = (!other, other);
        Assert.Equal(!other, vm.IsPoe1);
        Assert.True(vm.ShowsAll);
        Assert.All(All(vm), i => Assert.True(i.IsShown));
    }

    [Fact]
    public async Task What_waits_is_counted_and_apply_writes_hidden_patches_too() // FT-2, FT-6
    {
        async Task<byte[]> Applied(bool filtered)
        {
            using var game = Game();
            var vm = Open(game, "camera");
            await vm.InstallCheck;
            // Nothing is known about this install, so nothing waits.
            Assert.False(vm.OffersWaiting);
            await vm.ApplyCommand.ExecuteAsync(null);
            Assert.StartsWith("Applied 1 patch", vm.StatusText);
            Assert.False(vm.OffersWaiting);
            var before = game.Read(Character);

            var camera = (CameraViewModel)Row(vm, "camera").Settings;
            camera.Zoom = 3.0;
            Assert.True(vm.OffersWaiting);
            Assert.Equal("Not applied yet: 1", vm.WaitingText);
            vm.ShowsWaiting = true;
            Assert.Equal(["camera"], Shown(vm));
            // Back by hand: the tile and the button stay under the pointer.
            camera.Zoom = Patches.Camera.DefaultZoom;
            Assert.Equal((true, "Not applied yet: 0"), (vm.OffersWaiting, vm.WaitingText));
            Assert.Equal(["camera"], Shown(vm));

            camera.Zoom = 3.0;
            if (filtered)
            {
                vm.ShowsOff = true;
                Assert.DoesNotContain("camera", Shown(vm));
            }
            await vm.ApplyCommand.ExecuteAsync(null);
            Assert.StartsWith("Applied 1 patch", vm.StatusText);
            // After the run nothing waits, so that filter is over. Another one stays.
            Assert.Equal((!filtered, filtered, false), (vm.ShowsAll, vm.ShowsOff, vm.OffersWaiting));
            Assert.NotEqual(before, game.Read(Character));
            return game.Read(Character)!;
        }

        Assert.Equal(await Applied(false), await Applied(true));
    }

    [Fact]
    public Task The_window_hides_the_tiles_and_a_click_filters_again() => session.Run((window, vm) => // FT-1, FT-3
    {
        List<string?> Tiles()
        {
            Dispatcher.UIThread.RunJobs();
            return [.. window.GetVisualDescendants().OfType<RadioButton>().Where(r => r.GroupName == "patches" && r.IsEffectivelyVisible).Select(AutomationProperties.GetName)];
        }
        RadioButton Button(string text) => window.GetVisualDescendants().OfType<RadioButton>().Single(r => r.GroupName == "filter" && r.Content as string == text);

        Assert.Equal(All(vm).Count(), Tiles().Count);
        Row(vm, "camera").IsSelected = Row(vm, "shadow").IsSelected = true;
        Button("On").IsChecked = true;
        Assert.Equal([Row(vm, "camera").Name, Row(vm, "shadow").Name], Tiles());
        Row(vm, "camera").IsSelected = false;
        Assert.Equal(2, Tiles().Count);
        Assert.True(Button("On").Command!.CanExecute(Button("On").CommandParameter));
        Button("On").Command!.Execute(Button("On").CommandParameter);
        Assert.Equal([Row(vm, "shadow").Name], Tiles());
        Button("All").IsChecked = true;
        Assert.Equal(All(vm).Count(), Tiles().Count);
    });
}
