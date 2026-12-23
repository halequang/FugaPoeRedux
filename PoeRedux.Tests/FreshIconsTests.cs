using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Diagnostics;
using Xunit;
using static PoeRedux.Tests.MissingUniquesTests;

namespace PoeRedux.Tests;

/// <summary>The icon list after a game update. The FI rules are in docs/product/requirements.md.</summary>
public sealed class FreshIconsTests
{
    // The generated game has the names of the icons but no pictures.
    private const string NamesOnly = "Could not read the icon pictures, so the list shows names: ";
    private const string Chosen = "OldIcon", Added = "NewIcon", Always = "QuestObject";

    private static Dictionary<string, byte[]> Icons(params string[] names) => new()
    {
        ["data/minimapicons.datc64"] = Table(8, names.Select(n => new Row().String(0, n))),
    };

    private static (MonsterIconsViewModel Panel, IconPickerViewModel Picker, MonsterIcons Patch) Panel()
    {
        var patch = new MonsterIcons(PoeGame.PoE1);
        patch.SetIcon("rare", Chosen);
        var panel = new MonsterIconsViewModel(patch, new IconCatalog(PoeGame.PoE1));
        return (panel, panel.Switches.Single(s => s.Id == "rare").Icon!, patch);
    }

    private static void Update(TestGame game, params string[] names)
    {
        game.Install(Icons(names));
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(1));
    }

    private static IEnumerable<string> Names(IconPickerViewModel picker) => picker.Matches.Select(i => i.Name);

    [Fact]
    public async Task The_picker_offers_the_icons_of_the_updated_game() // FI-1
    {
        using var game = new TestGame(Icons(Always, Chosen));
        var (panel, picker, _) = Panel();
        await panel.LoadAsync(game.IndexPath);
        Assert.Equal([Always, Chosen], Names(picker));

        Update(game, Always, Chosen, Added);
        await panel.LoadAsync(game.IndexPath);

        Assert.Equal([Always, Chosen, Added], Names(picker));
    }

    [Fact]
    public async Task An_unchanged_file_is_not_read_again() // FI-1
    {
        using var game = new TestGame(Icons(Always, Chosen));
        var (panel, picker, _) = Panel();
        await panel.LoadAsync(game.IndexPath);
        var icon = picker.Matches[0];

        await panel.LoadAsync(game.IndexPath);
        await panel.LookAgain(game.IndexPath);

        Assert.Same(icon, picker.Matches[0]);
    }

    [Fact]
    public async Task An_icon_that_is_gone_stays_chosen_and_is_marked() // FI-2
    {
        using var game = new TestGame(Icons(Always, Chosen));
        var (panel, picker, patch) = Panel();
        Assert.Equal(Chosen, picker.InUse); // nothing was read yet, so nothing is known to be gone
        await panel.LoadAsync(game.IndexPath);
        Assert.Equal(Chosen, picker.InUse);

        Update(game, Always, Added);
        await panel.LoadAsync(game.IndexPath);

        Assert.Equal(Chosen, patch.IconOf("rare"));
        Assert.Equal(Chosen + " (no longer in the game)", picker.InUse);
        Phrase.Language = Language.Vietnamese;
        try
        {
            Assert.Equal($"Đang dùng: {Chosen} (không còn trong game)", picker.InUseText);
        }
        finally
        {
            Phrase.Language = Language.English;
        }

        Update(game, Always, Chosen);
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(2));
        await panel.LoadAsync(game.IndexPath);
        Assert.Equal(Chosen, picker.InUse);
    }

    [Fact]
    public async Task The_old_icons_can_be_used_while_the_new_ones_are_read() // FI-3
    {
        using var game = new TestGame(Icons(Always, Chosen));
        var (panel, picker, patch) = Panel();
        await panel.LoadAsync(game.IndexPath);
        var changes = 0;
        panel.Changed += (_, _) => changes++;
        var seen = new List<string[]>();
        picker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(picker.Matches))
                seen.Add([.. Names(picker)]);
        };

        Update(game, Always, Added);
        await panel.LoadAsync(game.IndexPath);

        // It went from the old list to the new one, and was never empty.
        Assert.Equal([[Always, Added]], seen);
        Assert.StartsWith(NamesOnly, picker.Note);
        Assert.Equal((0, Chosen), (changes, patch.IconOf("rare")));
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_keeps_the_icons_and_is_tried_again() // FI-3
    {
        using var game = new TestGame(Icons(Always, Chosen));
        var (panel, picker, _) = Panel();
        await panel.LoadAsync(game.IndexPath);
        var index = File.ReadAllBytes(game.IndexPath);

        File.WriteAllBytes(game.IndexPath, [1, 2, 3]); // the launcher is still writing it
        var broken = DateTime.UtcNow.AddMinutes(1);
        File.SetLastWriteTimeUtc(game.IndexPath, broken);
        await panel.LoadAsync(game.IndexPath);
        Assert.StartsWith("Could not read the icons: ", picker.Note);
        Assert.Equal([Always, Chosen], Names(picker));

        File.WriteAllBytes(game.IndexPath, index);
        File.SetLastWriteTimeUtc(game.IndexPath, broken); // even when the time tells nothing
        await panel.LoadAsync(game.IndexPath);
        Assert.StartsWith(NamesOnly, picker.Note);
    }

    [Fact]
    public async Task Another_game_file_never_shows_the_icons_of_the_last_one() // FI-3
    {
        using var game = new TestGame(Icons(Always, Chosen));
        using var other = new TestGame(Icons(Added));
        var (panel, picker, _) = Panel();
        await panel.LoadAsync(game.IndexPath);

        var loading = panel.LoadAsync(other.IndexPath);
        Assert.DoesNotContain(Always, Names(picker));
        await loading;
        Assert.Equal([Added], Names(picker));

        await panel.LoadAsync(null);
        Assert.Empty(picker.Matches);
        Assert.Equal(Chosen, picker.InUse);
    }

    [Theory]
    [InlineData("monster-icons")]
    [InlineData("unique-items")]
    public async Task Coming_back_to_the_window_reads_them_for_the_open_panel(string id) // FI-1, FI-4
    {
        using var game = new TestGame(Icons(Always, Chosen));
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.InstallCheck;
        var items = window.Groups.SelectMany(g => g.Items).ToList();
        var icons = ((MonsterIconsViewModel)items.Single(i => i.Id == "monster-icons").Settings).Switches.First(s => s.Icon is not null).Icon!;
        window.Current = items.Single(i => i.Id == id);
        await Until(() => Names(icons).Contains(Chosen));

        Update(game, Always, Added);
        window.LookAgain(); // returns before the icons are read

        await Until(() => Names(icons).Contains(Added));
        Assert.DoesNotContain(Chosen, Names(icons));
    }

    private static async Task Until(Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); !done(); await Task.Delay(20, TestContext.Current.CancellationToken))
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "The icons were not read.");
    }
}
