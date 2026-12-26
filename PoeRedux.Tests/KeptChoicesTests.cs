using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using System.Globalization;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>What a player chose comes back from the settings file as it was. The KC rules are in docs/product/parts.</summary>
public sealed class KeptChoicesTests : IDisposable
{
    private readonly string _path = AppSettings.FilePath;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-kept");

    public KeptChoicesTests() => AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");

    public void Dispose()
    {
        AppSettings.FilePath = _path;
        _folder.Delete(true);
    }

    /// <summary>Every patch with options, in both games.</summary>
    public static TheoryData<PoeGame, string> Patches
    {
        get
        {
            var data = new TheoryData<PoeGame, string>();
            foreach (var game in Enum.GetValues<PoeGame>())
                foreach (var patch in PatchCatalog.Create(game).Where(p => p is IPatchSettings))
                    data.Add(game, patch.Id);
            return data;
        }
    }

    private static IPatch New(PoeGame game, string id) => PatchCatalog.Create(game).Single(p => p.Id == id);

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>All that a player can choose in a patch, read from the patch and not from what it saves.</summary>
    private static SortedDictionary<string, string> State(IPatch patch, PoeGame game)
    {
        var state = new SortedDictionary<string, string>(StringComparer.Ordinal);
        switch (patch)
        {
            case ColorMods colors:
                foreach (var group in colors.Groups)
                    state["color " + group.Id] = group.Color.Hex;
                // A line at its default is the same as one without a choice.
                var untouched = (ColorMods)New(game, colors.Id);
                foreach (var key in colors.Choices.Keys.Union(untouched.Choices.Keys).Where(k => colors.ChoiceFor(k) != untouched.ChoiceFor(k)))
                    state["line " + key] = colors.ChoiceFor(key).ToString();
                break;
            case UniqueItems uniques:
                state["icon"] = uniques.Icon;
                foreach (var name in uniques.Selected)
                    state["unique " + name] = "";
                foreach (var (name, icon) in uniques.OwnIcons)
                    state["own icon " + name] = icon;
                break;
            case Camera camera:
                state["zoom"] = Number(camera.ZoomLevel);
                break;
            case Minimap map:
                state["boundary"] = map.BoundaryColor.Hex + " " + Number(map.BoundaryOpacity);
                state["floor"] = map.WalkableColor.Hex + " " + Number(map.WalkableOpacity);
                state["edges"] = map.EdgeColor.Hex + " " + Number(map.EdgeOpacity);
                break;
            case SwitchPatch switches:
                foreach (var s in switches.Switches)
                {
                    state["switch " + s.Id] = switches.Off.Contains(s.Id) ? "off" : "on";
                    if (switches is MonsterIcons icons && icons.IconOf(s.Id) is { } icon)
                        state["icon " + s.Id] = icon;
                }
                break;
            case FolderSweepPatch folders:
                state["choice"] = folders.KeptAs.ToString();
                state["hides only"] = folders.HidesOnly.ToString();
                foreach (var folder in folders.Kept)
                    state["kept " + folder] = "";
                foreach (var folder in folders.Hidden)
                    state["hidden " + folder] = "";
                break;
            default:
                Assert.Fail(patch.Id + " has options that this test does not know");
                break;
        }
        return state;
    }

    /// <summary>Each single thing that a player can change in a patch.</summary>
    private static List<Action<IPatch>> Changes(IPatch patch)
    {
        var changes = new List<Action<IPatch>>();
        void Add<T>(Action<T> change) => changes.Add(p => change((T)p));
        switch (patch)
        {
            case ColorMods colors:
                foreach (var group in colors.Groups.Select(g => g.Id))
                    Add<ColorMods>(p => p.Groups.Single(g => g.Id == group).Color = new Rgb(0, 9, 255));
                foreach (var key in colors.Choices.Keys.Append("a_line_of_a_new_league").Append("%_with +signs\"and\\more"))
                {
                    Add<ColorMods>(p => p.Choices[key] = p.ChoiceFor(key) with { Enabled = !p.ChoiceFor(key).Enabled });
                    Add<ColorMods>(p => p.Choices[key] = p.ChoiceFor(key) with { Group = p.Groups.Last(g => g.Id != p.ChoiceFor(key).Group).Id });
                }
                break;
            case UniqueItems:
                Add<UniqueItems>(p => p.Icon = "StarRed");
                foreach (var name in (string[])["Mageblood", "Doedre's Skin", "Maelström Staff", "Name With \"Quotes\" \\ And / More"])
                {
                    Add<UniqueItems>(p => p.Selected.Add(name));
                    Add<UniqueItems>(p => p.SetIcon(name, "LootFilterSmallBlueCircle"));
                    // The icon that all have now: it stays its own when that one changes later (OI-3).
                    Add<UniqueItems>(p => p.SetIcon(name, p.Icon));
                }
                break;
            case Camera:
                foreach (var zoom in (double[])[0, 0.1, 1.0 / 3, 2.4, 9.9])
                    Add<Camera>(p => p.ZoomLevel = zoom);
                break;
            case Minimap:
                Add<Minimap>(p => p.BoundaryColor = new Rgb(1, 2, 3));
                Add<Minimap>(p => p.WalkableColor = new Rgb(4, 5, 6));
                Add<Minimap>(p => p.EdgeColor = new Rgb(7, 8, 9));
                foreach (var opacity in (double[])[0, 1.0 / 3, 1])
                {
                    Add<Minimap>(p => p.BoundaryOpacity = opacity);
                    Add<Minimap>(p => p.WalkableOpacity = opacity);
                    Add<Minimap>(p => p.EdgeOpacity = opacity);
                }
                break;
            case SwitchPatch switches:
                foreach (var id in switches.Switches.Select(s => s.Id))
                {
                    Add<SwitchPatch>(p => { if (!p.Off.Remove(id)) p.Off.Add(id); });
                    if (switches is MonsterIcons icons && icons.IconOf(id) is not null)
                        Add<MonsterIcons>(p => p.SetIcon(id, "Chosen_" + id.Length));
                }
                break;
            case FolderSweepPatch folders:
                foreach (var folder in folders.DefaultKept)
                    Add<FolderSweepPatch>(p => p.Kept.Remove(folder));
                Add<FolderSweepPatch>(p => p.Kept.Clear());
                Add<FolderSweepPatch>(p => p.Kept.Add(p.Root + "/my_boss"));
                Add<FolderSweepPatch>(p => p.Kept.Add(p.Root + "/my_boss/one.pet"));
                if (folders.SafeKept.Count > 0)
                {
                    Add<FolderSweepPatch>(p => p.Choice = KeptChoice.Safe);
                    Add<FolderSweepPatch>(p => p.Hidden.Add(p.Root + "/my_skill"));
                    Add<FolderSweepPatch>(p => p.HidesOnly = !p.HidesOnly);
                }
                break;
        }
        Assert.NotEmpty(changes);
        return changes;
    }

    // Through the file, as at the next start of the app, and into a patch that had other choices.
    private static IPatch Restart(IPatch patch, PoeGame game, List<string> ignored)
    {
        var settings = new AppSettings { Game = game };
        if (((IPatchSettings)patch).SaveSettings() is { } saved)
            settings.For(game).PatchSettings[patch.Id] = saved;
        settings.Save();
        var next = New(game, patch.Id);
        foreach (var change in Changes(next))
            change(next);
        ((IPatchSettings)next).LoadSettings(AppSettings.Load().For(game).PatchSettings.GetValueOrDefault(patch.Id) ?? [], ignored.Add);
        return next;
    }

    private static void ComesBack(IPatch patch, PoeGame game, string what)
    {
        var ignored = new List<string>();
        var (before, after) = (State(patch, game), State(Restart(patch, game, ignored), game));
        var lost = before.Except(after).Select(s => $"lost {s.Key}={s.Value}").Concat(after.Except(before).Select(s => $"gained {s.Key}={s.Value}")).ToList();
        Assert.True(lost.Count == 0, $"{game} {patch.Id}, {what}: {string.Join("; ", lost.Take(10))}");
        Assert.Empty(ignored);
    }

    [Theory, MemberData(nameof(Patches))]
    public void Each_choice_alone_comes_back(PoeGame game, string id) // KC-1
    {
        ComesBack(New(game, id), game, "the defaults");
        var count = Changes(New(game, id)).Count;
        for (var i = 0; i < count; i++)
        {
            var patch = New(game, id);
            Changes(patch)[i](patch);
            ComesBack(patch, game, "change " + i);
        }
    }

    [Theory, MemberData(nameof(Patches))]
    public void Choices_together_come_back(PoeGame game, string id) // KC-1
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var random = new Random(seed);
            var patch = New(game, id);
            var share = random.NextDouble();
            var changes = Changes(patch).Where(_ => random.NextDouble() < share).ToArray();
            random.Shuffle(changes);
            foreach (var change in changes)
                change(patch);
            ComesBack(patch, game, "seed " + seed);
        }
    }

    [Theory, MemberData(nameof(Patches))]
    public void Defaults_are_not_saved(PoeGame game, string id) // KC-2
    {
        var patch = (IPatchSettings)New(game, id);
        Assert.Null(patch.SaveSettings());
        foreach (var change in Changes((IPatch)patch))
            change((IPatch)patch);
        Assert.NotNull(patch.SaveSettings());
        patch.ResetSettings();
        Assert.Null(patch.SaveSettings());
        Assert.Equal(State(New(game, id), game), State((IPatch)patch, game));
    }

    private static MonsterIcons Icons(PoeGame game, string json)
    {
        var icons = (MonsterIcons)New(game, "monster-icons");
        ((IPatchSettings)icons).LoadSettings(JsonNode.Parse(json)!.AsObject(), i => Assert.Fail("ignored " + i));
        return icons;
    }

    private static readonly string[] Rarities = ["normal", "magic", "rare", "unique"];

    // Before the switches by rarity (2026-12-04), one switch and one icon stood for all monsters.
    [Theory, InlineData(PoeGame.PoE1), InlineData(PoeGame.PoE2)]
    public void The_one_icon_of_an_older_version_goes_to_every_rarity(PoeGame game) // KC-3
    {
        var icons = Icons(game, """{"on":["all"],"monsterIcon":"Old","bossIcon":"OldBoss"}""");

        Assert.All(Rarities, id => Assert.Equal((id, "Old", false), (id, icons.IconOf(id), icons.Off.Contains(id))));
        Assert.Equal("OldBoss", icons.IconOf("bosses"));
        Assert.Equal(((MonsterIcons)New(game, "monster-icons")).IconOf("distant"), icons.IconOf("distant"));
        // From the next save on it is in the new format.
        Assert.Null(((IPatchSettings)icons).SaveSettings()!["monsterIcon"]);
        ComesBack(icons, game, "older format");
    }

    [Theory, InlineData(PoeGame.PoE1), InlineData(PoeGame.PoE2)]
    public void A_newer_icon_wins_over_the_older_one(PoeGame game) // KC-3
    {
        var icons = Icons(game, """{"monsterIcon":"Old","rareIcon":"New"}""");

        Assert.Equal(["Old", "Old", "New", "Old"], Rarities.Select(icons.IconOf));
    }
}
