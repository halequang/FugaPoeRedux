using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Mod lines that a league added. The NL rules are in docs/product/requirements.md.</summary>
public sealed class NewLinesTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-tests-");

    public NewLinesTests() => AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");
    public void Dispose() => _folder.Delete(true);

    // A start of the app: what was saved, and a panel that has not read the game yet.
    private static (AppSettings Settings, ColorModsViewModel Panel) Start(PoeGame game = PoeGame.PoE2)
    {
        var settings = AppSettings.Load();
        var patch = new ColorMods(game);
        settings.For(game).ApplyTo([patch]);
        return (settings, new ColorModsViewModel(patch));
    }

    private static void Close(AppSettings settings, ColorModsViewModel panel)
    {
        settings.For(panel.Patch.Game).CaptureFrom([panel.Patch], []);
        settings.Save();
    }

    private static void Read(ColorModsViewModel panel, params string[] keys) => panel.ShowLines(keys.Select(k => new ModLine(k, "Text of " + k, "Area")));

    private static string[] New(ColorModsViewModel panel) => [.. panel.Lines.Where(l => l.IsNew).Select(l => l.Key)];

    private static string[] Shown(ColorModsViewModel panel) => [.. panel.Categories.SelectMany(c => c.Lines).Select(l => l.Key)];

    [Fact]
    public void Exactly_the_added_lines_are_new_until_they_are_marked_as_seen() // NL-1, NL-2, NL-4
    {
        var (settings, panel) = Start();
        Read(panel, "a", "b");
        Close(settings, panel);

        (settings, panel) = Start();
        Read(panel, "a", "b", "c", "d", "e");
        Assert.Equal(["c", "d", "e"], New(panel));
        Assert.Equal((true, "3 NEW LINES"), (panel.HasNewLines, panel.NewLinesText));
        Close(settings, panel);

        // Opening the panel again is not the same as having seen them.
        (settings, panel) = Start();
        Read(panel, "a", "b", "c", "d", "e");
        Assert.Equal(["c", "d", "e"], New(panel));
        panel.MarkAsSeenCommand.Execute(null);
        Assert.Empty(New(panel));
        Assert.False(panel.HasNewLines);
        Close(settings, panel);

        (_, panel) = Start();
        Read(panel, "a", "b", "c", "d", "e");
        Assert.Empty(New(panel));
    }

    [Fact]
    public void The_first_list_marks_nothing() // NL-3
    {
        var (_, panel) = Start();
        Read(panel); // while the game is read, the list is empty
        Read(panel, "a", "b");
        Assert.Empty(New(panel));
        Read(panel);
        Assert.False(panel.HasNewLines);
        Read(panel, "a", "b", "c");
        Assert.Equal(["c"], New(panel));
        Assert.Equal("1 NEW LINE", panel.NewLinesText);
    }

    [Fact]
    public void A_line_that_comes_back_is_not_new()
    {
        var (settings, panel) = Start();
        Read(panel, "a", "b");
        Read(panel, "a");
        Close(settings, panel);
        (_, panel) = Start();
        Read(panel, "a", "b");
        Assert.Empty(New(panel));
    }

    [Fact]
    public void Each_game_has_its_own_list() // NL-1
    {
        var (settings, panel) = Start(PoeGame.PoE2);
        Read(panel, "a");
        Close(settings, panel);
        (_, var other) = Start(PoeGame.PoE1);
        Read(other, "x", "y");
        Assert.Empty(New(other));
    }

    [Fact]
    public void The_filter_shows_new_lines_and_goes_back_once_they_are_seen() // NL-2, NL-4
    {
        var (_, panel) = Start();
        Read(panel, "a", "b");
        Read(panel, "a", "b", "c");
        Assert.Contains(LineFilter.New, panel.Filters);
        Assert.Equal("New", LabelConverter.Instance.Convert(LineFilter.New, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
        panel.Filter = LineFilter.New;
        Assert.Equal(["c"], Shown(panel));
        Assert.Equal("New: Text of c", panel.Lines[2].SpokenText);

        panel.MarkAsSeenCommand.Execute(null);

        Assert.Equal(LineFilter.All, panel.Filter);
        Assert.Equal(["a", "b", "c"], Shown(panel));
        Assert.Equal("Text of c", panel.Lines[2].SpokenText);
    }

    [Fact]
    public void A_new_line_gets_no_color_and_a_reset_keeps_the_marks() // NL-5
    {
        var (_, panel) = Start();
        Read(panel, "a");
        var before = panel.Patch.SaveSettings()?.ToJsonString();
        Read(panel, "a", "zzz_new");
        Assert.False(panel.Lines[1].IsOn);
        Assert.Equal(before, panel.Patch.SaveSettings()?.ToJsonString());

        panel.Patch.ResetSettings();
        panel.Reload();
        Assert.Equal(["zzz_new"], New(panel));
    }

    [Theory]
    [InlineData("""{"lines":5}""")]
    [InlineData("""{"lines":{"known":["a"],"new":7}}""")]
    [InlineData("{}")]
    public void Settings_without_a_usable_list_start_a_new_one(string saved)
    {
        File.WriteAllText(AppSettings.FilePath, "{\"games\":{\"PoE2\":" + saved + "}}");
        var (_, panel) = Start();
        Read(panel, "a", "b");
        Assert.Empty(New(panel));
        Read(panel, "a", "b", "c");
        Assert.Equal(["c"], New(panel));
    }
}
