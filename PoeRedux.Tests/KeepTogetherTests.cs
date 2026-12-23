using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Keeping a folder in Effects and Particles at once. The KT rules are in docs/product/requirements.md.</summary>
public class KeepTogetherTests
{
    private const string Boss = "metadata/effects/test_boss";
    private const string Other = "metadata/effects/test_other";
    private static readonly string[] Types = [".epk", ".ao", ".pet", ".trl"];

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    private static Dictionary<string, byte[]> Files(params string[] folders) => folders
        .SelectMany(f => Types.Select(t => f + "/x" + t))
        .ToDictionary(p => p, p => Utf16(p.EndsWith(".ao", StringComparison.Ordinal) ? "client\r\n{\r\n\tParticleEffects\r\n\t{\r\n\t\ta = 1\r\n\t}\r\n}\r\n" : "1 " + p));

    /// <summary>The rows of Effects, Particles and Microtransactions, joined as the window joins them.</summary>
    private sealed class Panels
    {
        private readonly List<PatchItemViewModel> _rows;

        public Panels(PoeGame game = PoeGame.PoE1, JsonObject? effects = null, bool on = true)
        {
            var patches = PatchCatalog.Create(game).OfType<FolderSweepPatch>().ToList();
            if (effects is not null)
                patches.Single(p => p.Id == "effects").LoadSettings(effects);
            _rows = patches.Select(p => new PatchItemViewModel(p, new FoldersViewModel(p)) { IsSelected = on }).ToList();
            FoldersViewModel.Pair(_rows.Select(r => r.Settings));
        }

        public PatchItemViewModel Row(string id) => _rows.Single(r => r.Id == id);
        public FoldersViewModel Effects => (FoldersViewModel)Row("effects").Settings;
        public FoldersViewModel Particles => (FoldersViewModel)Row("particles").Settings;
        public FoldersViewModel Mtx => (FoldersViewModel)Row("mtx").Settings;
        public IPatch[] Patches => [Effects.Patch, Particles.Patch];
    }

    private static void Add(FoldersViewModel panel, string folder, bool both = true)
    {
        panel.AddToBoth = both;
        panel.NewFolder = folder;
        Assert.True(panel.AddCommand.CanExecute(null));
        panel.AddCommand.Execute(null);
    }

    private static KeptFolderViewModel? Find(FoldersViewModel panel, string folder) => panel.Kept.SingleOrDefault(k => k.Folder == folder);

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void All_files_of_a_folder_kept_once_stay(PoeGame which) // KT-1
    {
        using var game = new TestGame(Files(Boss, Other));
        var before = Files(Boss, Other);
        var panels = new Panels(which);
        Assert.True(panels.Effects.AddToBoth);
        Add(panels.Effects, Boss + "/");

        game.Apply(panels.Patches);

        Assert.All(Types, t => Assert.Equal(before[Boss + "/x" + t], game.Read(Boss + "/x" + t)));
        Assert.All(Types, t => Assert.NotEqual(before[Other + "/x" + t], game.Read(Other + "/x" + t)));
    }

    [Fact]
    public void Without_the_box_only_one_list_has_it() // KT-1
    {
        using var game = new TestGame(Files(Boss));
        var before = Files(Boss);
        var panels = new Panels();
        Add(panels.Particles, Boss, both: false);

        game.Apply(panels.Patches);

        Assert.DoesNotContain(Boss, panels.Effects.Patch.Kept);
        Assert.Equal([".pet", ".trl"], Types.Where(t => before[Boss + "/x" + t].SequenceEqual(game.Read(Boss + "/x" + t)!)));
    }

    [Fact]
    public void The_box_also_works_while_the_other_patch_is_off() // KT-1
    {
        var panels = new Panels(on: false);
        var summary = panels.Row("effects").Summary;

        Add(panels.Particles, Boss);

        Assert.Contains(Boss, panels.Effects.Patch.Kept);
        Assert.NotNull(Find(panels.Effects, Boss));
        Assert.NotEqual(summary, panels.Row("effects").Summary);
        Assert.Equal("Also in Effects", panels.Particles.AlsoText);
    }

    [Fact]
    public void Microtransactions_has_no_box()
    {
        var mtx = new Panels().Mtx;
        Assert.False(mtx.ShowAlso);
        Add(mtx, "metadata/effects/microtransactions/test");
        Assert.All(mtx.Kept, k => Assert.False(k.HasNote));
    }

    [Theory]
    [InlineData("metadata/particles")]
    [InlineData("metadata/particles/boss")]
    [InlineData("metadata/effects/boss/x.pet")]
    public void What_only_particles_has_is_offered_there(string path) // KT-2
    {
        var panels = new Panels();
        panels.Effects.NewFolder = path;
        Assert.False(panels.Effects.AddCommand.CanExecute(null));
        Assert.Equal("Effects has no files there. Add it in Particles.", panels.Effects.WrongList);

        panels.Particles.NewFolder = path;
        Assert.False(panels.Particles.CanAlso);
        Add(panels.Particles, path);

        Assert.DoesNotContain(path, panels.Effects.Patch.Kept);
        Assert.False(Find(panels.Particles, path)!.HasNote);
    }

    [Fact]
    public void A_folder_with_a_similar_name_is_not_under_particles() // KT-2
    {
        var panels = new Panels();
        Add(panels.Effects, "metadata/particles_test");
        Assert.Contains("metadata/particles_test", panels.Particles.Patch.Kept);
    }

    [Fact]
    public void Stop_keeping_offers_the_other_list() // KT-3
    {
        var panels = new Panels();
        Add(panels.Effects, Boss);
        var count = panels.Effects.KeptCount;

        Find(panels.Effects, Boss)!.RemoveCommand.Execute(null);

        var row = Find(panels.Effects, Boss)!;
        Assert.Equal((false, "Also stop in Particles", count - 1), (row.IsKept, row.NoteAction, panels.Effects.KeptCount));
        Assert.Contains(Boss, panels.Particles.Patch.Kept);

        row.FollowInOtherCommand.Execute(null);

        Assert.Null(Find(panels.Effects, Boss));
        Assert.DoesNotContain(Boss, panels.Particles.Patch.Kept);
        Assert.Null(Find(panels.Particles, Boss));
    }

    [Fact]
    public void The_offer_goes_when_the_panel_closes() // KT-3
    {
        var panels = new Panels();
        Add(panels.Effects, Boss);
        Find(panels.Effects, Boss)!.RemoveCommand.Execute(null);

        panels.Effects.Close();

        Assert.Null(Find(panels.Effects, Boss));
        Assert.Contains(Boss, panels.Particles.Patch.Kept);
    }

    [Fact]
    public void Choosing_another_patch_closes_the_panel() // KT-3
    {
        using var game = new TestGame(Files(Boss)); // its folder also holds the settings, so that the real ones are not read
        AppSettings.FilePath = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "settings.json");
        var window = new MainWindowViewModel(checkForUpdate: false);
        var effects = window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "effects");
        window.Current = effects;
        var panel = (FoldersViewModel)effects.Settings;
        Add(panel, Boss);
        Find(panel, Boss)!.RemoveCommand.Execute(null);
        Assert.NotNull(Find(panel, Boss));

        window.Current = window.Groups[0].Items[0];

        Assert.Null(Find(panel, Boss));
    }

    [Fact]
    public void Nothing_is_offered_when_only_this_list_had_it() // KT-3
    {
        var panels = new Panels();
        Add(panels.Effects, Boss, both: false);
        Find(panels.Effects, Boss)!.RemoveCommand.Execute(null);
        Assert.Null(Find(panels.Effects, Boss));
    }

    [Fact]
    public void An_old_list_is_unchanged_and_its_row_says_what_is_hidden() // KT-4, KT-7
    {
        var saved = new JsonObject { ["keep"] = new JsonArray(Boss) };
        var panels = new Panels(effects: saved);

        var row = Find(panels.Effects, Boss)!;
        Assert.Equal(("Particles still hides its particles.", "Keep in Particles"), (row.Note, row.NoteAction));
        Assert.Equal(saved.ToJsonString(), panels.Effects.Patch.SaveSettings()!.ToJsonString());
        Assert.Null(panels.Particles.Patch.SaveSettings());

        row.FollowInOtherCommand.Execute(null);

        Assert.False(row.HasNote);
        Assert.Contains(Boss, panels.Particles.Patch.Kept);
    }

    [Fact]
    public void The_note_follows_the_switch_and_the_list_of_the_other_patch() // KT-4
    {
        var panels = new Panels(on: false);
        Add(panels.Particles, Boss, both: false);
        var row = Find(panels.Particles, Boss)!;
        Assert.False(row.HasNote);

        panels.Row("effects").IsSelected = true;
        Assert.Equal("Effects still hides its effects.", row.Note);

        Add(panels.Effects, Boss, both: false);
        Assert.False(row.HasNote);

        panels.Effects.ResetCommand.Execute(null);
        Assert.True(row.HasNote);

        panels.Row("effects").IsSelected = false;
        Assert.False(row.HasNote);
    }

    [Theory]
    [InlineData("metadata/effects/test_bo", false)] // the start of the path is enough
    [InlineData("metadata/effects/test_boss/deeper", true)]
    [InlineData("metadata/effects/test_other", true)]
    public void A_folder_counts_as_kept_as_the_patch_matches_it(string inParticles, bool noted) // KT-5
    {
        var panels = new Panels();
        Add(panels.Particles, inParticles, both: false);
        Add(panels.Effects, Boss, both: false);
        Assert.Equal(noted, Find(panels.Effects, Boss)!.HasNote);
    }

    [Fact]
    public void Shop_effects_belong_to_neither_patch() // KT-5
    {
        var panels = new Panels();
        Add(panels.Effects, "metadata/effects/microtransactions/test", both: false);
        Assert.False(Find(panels.Effects, "metadata/effects/microtransactions/test")!.HasNote);
    }

    [Fact]
    public void Shop_effects_stay_as_they_are() // KT-5
    {
        const string Shop = "metadata/effects/microtransactions/test";
        using var game = new TestGame(Files(Shop, Other));
        var before = Files(Shop);

        game.Apply(new Panels().Patches);

        Assert.All(before, f => Assert.Equal(f.Value, game.Read(f.Key)));
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Built_in_folders_have_no_note(PoeGame game) // KT-6
    {
        var panels = new Panels(game);
        Assert.All(panels.Effects.Kept.Concat(panels.Particles.Kept), k => Assert.False(k.HasNote));
    }

    [Fact]
    public void The_rows_stay_in_order_and_only_changed_ones_move()
    {
        var panels = new Panels();
        var untouched = panels.Effects.Kept.ToList();

        Add(panels.Effects, Boss);
        Add(panels.Effects, "metadata/zzz");
        Add(panels.Effects, "metadata/aaa");
        Find(panels.Effects, Boss)!.RemoveCommand.Execute(null);

        var folders = panels.Effects.Kept.Select(k => k.Folder).ToList();
        Assert.Equal(folders.Order(StringComparer.Ordinal), folders);
        Assert.Equal(untouched, panels.Effects.Kept.Where(untouched.Contains));

        panels.Effects.ResetCommand.Execute(null);
        Assert.Equal(untouched, panels.Effects.Kept);
    }
}
