using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using Xunit;
using static PoeRedux.Tests.MissingUniquesTests;

namespace PoeRedux.Tests;

/// <summary>The lists of the panels share one opening of the game file. The OO rules are in docs/product/parts.</summary>
public sealed class OpenOnceTests : IDisposable
{
    private readonly List<string> _opened = [];

    public OpenOnceTests() => GameLists.BeforeOpening = path => { lock (_opened) _opened.Add(path); };

    public void Dispose() => GameLists.BeforeOpening = null;

    private int Openings(TestGame game) { lock (_opened) return _opened.Count(p => p == game.IndexPath); }

    /// <summary>A PoE 2 with mod lines and the names of icons. It has no tables for Unique Items, so that list fails.</summary>
    private static Dictionary<string, byte[]> Files(params string[] lines) => new()
    {
        ["data/balance/minimapicons.datc64"] = Table(8, [new Row().String(0, "QuestObject")]),
        ["data/balance/stats.datc64"] = Table(8, lines.Select(l => new Row().String(0, l))),
        // The catalog wants at least 50 map mods.
        ["data/balance/mods.datc64"] = Table(420, Enumerable.Range(0, 60).Select(i =>
        {
            var row = new Row().String(0, "Map" + i).Key(30, i % lines.Length);
            row.Cells.Add((94, BitConverter.GetBytes(6)));
            row.Cells.Add((106, BitConverter.GetBytes(1)));
            return row;
        })),
        ["data/statdescriptions/map_stat_descriptions.csd"] = [.. Encoding.Unicode.GetPreamble(),
            .. Encoding.Unicode.GetBytes(string.Concat(lines.Select(l => $"description\r\n\t1 {l}\r\n\t1\r\n\t\t# \"{l} text\"\r\n")))],
    };

    private static void Update(TestGame game, params string[] lines)
    {
        game.Install(Files(lines));
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(1));
    }

    private static IEnumerable<string> Keys(ColorModsViewModel mods) => mods.Lines.Select(l => l.Key).Order();

    private static void AssertClosed(TestGame game)
    {
        using var alone = new FileStream(game.IndexPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Theory]
    [InlineData("color-mods")]
    [InlineData("monster-icons")]
    [InlineData("unique-items")]
    public async Task Opening_one_panel_reads_all_lists_at_once(string id) // OO-1, OO-2, OO-3
    {
        using var game = new TestGame(Files("a", "b"));
        AppSettings.FilePath = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "settings.json");
        var settings = new AppSettings { Game = PoeGame.PoE2 };
        settings.For(PoeGame.PoE2).Path = game.IndexPath;
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.InstallCheck;
        Assert.Equal(0, Openings(game)); // Camera is open, and it has no list

        var items = window.Groups.SelectMany(g => g.Items).ToList();
        window.Current = items.Single(i => i.Id == id);
        await Task.WhenAll(items.Select(i => i.Settings.Reading));

        Assert.Equal(1, Openings(game));
        AssertClosed(game);
        Assert.Equal(["a", "b"], Keys((ColorModsViewModel)items.Single(i => i.Id == "color-mods").Settings));
        Assert.Equal(["QuestObject"], ((MonsterIconsViewModel)items.Single(i => i.Id == "monster-icons").Settings)
            .Switches.First(s => s.Icon is not null).Icon!.Matches.Select(i => i.Name));
        Assert.StartsWith("Cannot read unique items: ", ((UniqueItemsViewModel)items.Single(i => i.Id == "unique-items").Settings).CatalogNote);
    }

    [Fact]
    public async Task A_list_that_is_asked_for_later_joins_until_the_file_changes() // OO-1
    {
        using var game = new TestGame(Files("a"));
        using var goOn = new ManualResetEventSlim();
        var first = GameLists.ReadAsync(game.IndexPath, _ => { goOn.Wait(TimeSpan.FromSeconds(30)); return 1; });
        var second = GameLists.ReadAsync(game.IndexPath, _ => 2);
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(1));
        // The open index is the old one, so this read must not use it.
        Assert.Equal(3, await GameLists.ReadAsync(game.IndexPath, _ => 3));
        Assert.False(first.IsCompleted || second.IsCompleted);

        goOn.Set();

        Assert.Equal(1, await first);
        Assert.Equal(2, await second);
        Assert.Equal(2, Openings(game));
        AssertClosed(game);
    }

    [Fact]
    public async Task Lists_that_are_asked_for_together_wait_for_each_other() // OO-1
    {
        using var game = new TestGame(Files("a"));
        Task<int>? first = null, second = null;
        GameLists.Together(() =>
        {
            first = GameLists.ReadAsync(game.IndexPath, _ => 1);
            Thread.Sleep(200); // long enough to read this small file
            Assert.Equal(0, Openings(game));
            GameLists.Together(() => second = GameLists.ReadAsync(game.IndexPath, _ => 2));
        });
        Assert.Equal(1, await first!);
        Assert.Equal(2, await second!);
        Assert.Equal(1, Openings(game));

        Assert.Throws<InvalidOperationException>(() => GameLists.Together(() =>
        {
            first = GameLists.ReadAsync(game.IndexPath, _ => 3);
            throw new InvalidOperationException();
        }));
        Assert.Equal(3, await first!); // what was asked for is still read
    }

    [Fact]
    public async Task The_first_list_does_not_wait_for_the_others() // OO-1
    {
        using var game = new TestGame(Files("a"));
        using var goOn = new ManualResetEventSlim();
        Task<int> first = null!, second = null!;
        GameLists.Together(() =>
        {
            first = GameLists.ReadAsync(game.IndexPath, _ => 1);
            second = GameLists.ReadAsync(game.IndexPath, _ => { goOn.Wait(TimeSpan.FromSeconds(30)); return 2; });
        });

        Assert.Equal(1, await first);
        Assert.False(second.IsCompleted);

        goOn.Set();
        Assert.Equal(2, await second);
    }

    [Fact]
    public async Task An_error_of_one_list_is_not_one_of_the_next() // OO-3
    {
        using var game = new TestGame(Files("a"));
        var bad = GameLists.ReadAsync<int>(game.IndexPath, _ => throw new InvalidDataException("bad"));
        var good = GameLists.ReadAsync(game.IndexPath, _ => 2);
        Assert.Equal("bad", (await Assert.ThrowsAsync<InvalidDataException>(() => bad)).Message);
        Assert.Equal(2, await good);
    }

    [Fact]
    public async Task A_file_that_does_not_open_ends_every_read_and_is_tried_again() // OO-3
    {
        using var game = new TestGame(Files("a"));
        var bytes = File.ReadAllBytes(game.IndexPath);
        File.WriteAllBytes(game.IndexPath, [1, 2, 3]);
        var reads = new[] { GameLists.ReadAsync(game.IndexPath, _ => 1), GameLists.ReadAsync(game.IndexPath, _ => 2) };
        foreach (var read in reads)
            await Assert.ThrowsAnyAsync<Exception>(() => read);

        File.WriteAllBytes(game.IndexPath, bytes);
        Assert.Equal(3, await GameLists.ReadAsync(game.IndexPath, _ => 3));
    }

    [Fact]
    public async Task An_icon_button_shows_no_name_while_the_pictures_are_read() // OO-4
    {
        using var game = new TestGame(Files("a"));
        var panel = new MonsterIconsViewModel(new MonsterIcons(PoeGame.PoE2), new IconCatalog(PoeGame.PoE2));
        var button = panel.Switches.First(s => s.Icon is not null).Icon!;
        Assert.True(button.ShowsName); // no game file, so no picture will come
        var seen = new List<bool>();
        button.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(button.ShowsName)) seen.Add(button.ShowsName); };

        await panel.LoadAsync(game.IndexPath);

        Assert.Equal([false, true], seen); // this game has names only
        await panel.LoadAsync(null);
        Assert.True(button.ShowsName);
        await panel.LoadAsync(game.IndexPath + ".gone.bin");
        Assert.True(button.ShowsName); // could not be read
    }

    [Fact]
    public async Task The_lines_stay_until_the_new_ones_are_read() // OO-5
    {
        using var game = new TestGame(Files("a", "b"));
        var mods = new ColorModsViewModel(new ColorMods(PoeGame.PoE2));
        await mods.LoadAsync(game.IndexPath);
        mods.SelectedLine = mods.Lines.Single(l => l.Key == "b");
        var seen = new List<string>();
        mods.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(mods.Lines)) seen.Add(string.Join(",", Keys(mods))); };

        Update(game, "b", "c");
        var reading = mods.LoadAsync(game.IndexPath);
        Assert.Same(reading, mods.Reading); // a run waits for it
        await reading;

        Assert.Equal(["b,c"], seen);
        Assert.Equal("b", mods.SelectedLine?.Key);
    }

    [Fact]
    public async Task A_change_made_while_the_lines_are_read_can_still_be_undone() // OO-5, BS-4, UR-2
    {
        using var game = new TestGame(Files("a", "b"));
        var mods = new ColorModsViewModel(new ColorMods(PoeGame.PoE2));
        await mods.LoadAsync(game.IndexPath);
        Update(game, "a", "b", "c");
        var reading = Task.CompletedTask;
        await OneAtATime.Do(() =>
        {
            reading = mods.LoadAsync(game.IndexPath);
            mods.TurnOnShownCommand.Execute(null);
        });
        await reading;

        Assert.True(mods.CanUndoBulk);
        mods.UndoBulkCommand.Execute(null);
        Assert.All(mods.Lines, l => Assert.False(l.IsOn));

        mods.Lines[0].IsOn = true;
        mods.ResetCommand.Execute(null);
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(2));
        await mods.LoadAsync(game.IndexPath);
        Assert.Equal("Undo reset", mods.ResetText);
        mods.ResetCommand.Execute(null);
        Assert.True(mods.Lines[0].IsOn);
    }

    [Theory]
    [InlineData("color-mods")]
    [InlineData("monster-icons")]
    [InlineData("unique-items")]
    public async Task Looking_at_a_list_never_saves_over_settings_that_were_out_of_reach(string id) // SC-5
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a locked file");
        using var game = new TestGame(Files("a", "b"));
        AppSettings.FilePath = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "settings.json");
        var settings = new AppSettings { Game = PoeGame.PoE2 };
        settings.For(PoeGame.PoE2).Path = game.IndexPath;
        settings.For(PoeGame.PoE2).Selected = ["camera"];
        settings.Save();
        var before = File.ReadAllText(AppSettings.FilePath);
        MainWindowViewModel window;
        using (new FileStream(AppSettings.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            window = new MainWindowViewModel(checkForUpdate: false);
        window.IsPoe2 = true;
        window.GamePath = game.IndexPath;
        await window.InstallCheck;
        var items = window.Groups.SelectMany(g => g.Items).ToList();
        typeof(MainWindowViewModel).GetField("_playerChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(window, false); // as when the one install was filled in at the start

        window.Current = items.Single(i => i.Id == id);
        await Task.WhenAll(items.Select(i => i.Settings.Reading));
        window.SaveSettings();

        Assert.Equal(before, File.ReadAllText(AppSettings.FilePath));
    }

    [Fact]
    public async Task Lines_that_can_no_longer_be_read_go_away_with_a_reason() // OO-3, OO-5
    {
        using var game = new TestGame(Files("a", "b"));
        var mods = new ColorModsViewModel(new ColorMods(PoeGame.PoE2));
        await mods.LoadAsync(game.IndexPath);
        File.WriteAllBytes(game.IndexPath, [1, 2, 3]);
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(1));

        await mods.LoadAsync(game.IndexPath);

        Assert.Empty(mods.Lines);
        Assert.StartsWith("Cannot read mod lines: ", mods.EmptyMessage);
    }

    [Fact]
    public async Task The_lines_of_another_file_are_never_shown() // OO-5
    {
        using var game = new TestGame(Files("a", "b"));
        using var other = new TestGame(Files("c"));
        var mods = new ColorModsViewModel(new ColorMods(PoeGame.PoE2));
        await mods.LoadAsync(game.IndexPath);

        var loading = Task.CompletedTask;
        await OneAtATime.Do(() =>
        {
            loading = mods.LoadAsync(other.IndexPath);
            Assert.Empty(mods.Lines);
        });
        await loading;
        Assert.Equal(["c"], Keys(mods));
    }
}
