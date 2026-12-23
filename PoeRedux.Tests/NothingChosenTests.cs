using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Patches that are on with nothing chosen in them. The NC rules are in docs/product/requirements.md.</summary>
public sealed class NothingChosenTests
{
    private const string A = "metadata/a.ot";
    private const string Env = "metadata/environmentsettings/x.env";
    private const string Rain = "{\r\n  \"rain_intensity\": 0.5\r\n}";

    private static Dictionary<string, byte[]> Files(string env = Rain) =>
        new() { [A] = Text("a"), [Env] = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(env)] };

    private static T With<T>(T patch, bool chosen) where T : IPatch
    {
        switch (patch)
        {
            case SwitchPatch switches when chosen: switches.Off.Clear(); break;
            case SwitchPatch switches: switches.Off.UnionWith(switches.Switches.Select(s => s.Id)); break;
            case UniqueItems uniques when chosen: uniques.Selected.Add("Headhunter"); break;
            case UniqueItems uniques: uniques.Selected.Clear(); break;
            case ColorMods colors:
                foreach (var key in colors.Choices.Keys.ToArray())
                    colors.Choices[key] = colors.Choices[key] with { Enabled = chosen };
                break;
        }
        return patch;
    }

    private static Notice Apply(TestGame game, params IPatch[] patches) => MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Every_patch_with_choices_says_when_none_is_made(PoeGame game) // NC-1
    {
        var withChoices = PatchCatalog.Create(game).Where(p => p is SwitchPatch or UniqueItems or ColorMods).ToList();
        Assert.True(withChoices.Count >= 6);

        Assert.All(withChoices, p => Assert.True(With(p, chosen: false).NothingChosen, p.Id));
        Assert.All(withChoices, p => Assert.False(With(p, chosen: true).NothingChosen, p.Id));
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Only_unique_items_starts_with_nothing_chosen(PoeGame game) => // NC-1
        Assert.Equal(["unique-items"], PatchCatalog.Create(game).Where(p => p.NothingChosen).Select(p => p.Id));

    [Fact]
    public void The_row_says_so_only_while_the_patch_is_on() // NC-2
    {
        var patch = new EnvironmentLayers();
        var settings = new SwitchesViewModel(patch);
        var row = new PatchItemViewModel(patch, settings);
        var told = 0;
        row.PropertyChanged += (_, e) => told += e.PropertyName == nameof(row.Summary) ? 1 : 0;

        foreach (var s in settings.Switches)
            s.IsOn = false;
        Assert.Equal("0 of 7", row.Summary);

        told = 0;
        row.IsSelected = true;
        Assert.Equal(("nothing chosen", 1), (row.Summary, told));

        settings.Switches[0].IsOn = true;
        Assert.Equal(("1 of 7", 2), (row.Summary, told));
    }

    [Fact]
    public void The_other_patches_are_a_success() // NC-3
    {
        using var game = new TestGame(Files());

        var notice = Apply(game, Append("1", A), new UniqueItems(PoeGame.PoE1));

        Assert.Equal(new Notice(NoticeKind.Success, Phrase.Raw("Applied 1 patch, 1 file changed. Unique Items has nothing chosen")), notice);
        Assert.Equal("a1", game.ReadText(A));
    }

    [Fact]
    public void Several_are_named_together() // NC-3
    {
        using var game = new TestGame(Files());

        var notice = Apply(game, new UniqueItems(PoeGame.PoE1), Append("1", A), With(new EnvironmentLayers(), chosen: false), With(new ColorMods(PoeGame.PoE1), chosen: false));

        Assert.Equal("Applied 1 patch, 1 file changed. Unique Items, Environment and Color Mods have nothing chosen", notice.Text);
    }

    [Fact]
    public void Taking_the_last_choice_away_restores_its_files() // NC-4
    {
        using var game = new TestGame(Files());
        var before = game.Read(Env);
        var patch = new EnvironmentLayers();
        patch.Off.UnionWith(patch.Switches.Select(s => s.Id).Where(id => id != "rain_intensity")); // the file has only rain
        Assert.Equal("Applied 1 patch, 1 file changed", Apply(game, patch).Text);
        Assert.NotEqual(before, game.Read(Env));

        var notice = Apply(game, With(patch, chosen: false));

        Assert.Equal(new Notice(NoticeKind.Success, Phrase.Raw("Applied 0 patches, 1 file changed, 1 restored. Environment has nothing chosen")), notice);
        Assert.Equal(before, game.Read(Env));
    }

    [Fact]
    public void With_nothing_to_do_at_all_it_is_a_warning() // NC-4
    {
        using var game = new TestGame(Files());
        var before = game.Snapshot();

        var notice = Apply(game, new UniqueItems(PoeGame.PoE1));

        Assert.Equal(new Notice(NoticeKind.Warning, Phrase.Raw("Applied 0 patches, 0 files changed. Unique Items has nothing chosen")), notice);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_patch_that_looked_and_found_nothing_is_still_reported() // NC-5
    {
        using var game = new TestGame(Files(env: "{ }"));

        var notice = Apply(game, Append("1", A), new EnvironmentLayers(), new UniqueItems(PoeGame.PoE1));

        Assert.Equal(new Notice(NoticeKind.Warning, Phrase.Raw("Applied 1 of 2 patches, 1 file changed")
            + ". Nothing found for Environment: wrong game or outdated PoE Redux. Unique Items has nothing chosen"), notice);
    }
}
