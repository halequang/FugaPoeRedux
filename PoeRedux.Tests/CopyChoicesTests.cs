using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Taking the choices of one game along to the other. The CG rules are in docs/product/requirements.md.</summary>
public sealed class CopyChoicesTests : IAsyncDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "poeredux-copy-" + Guid.NewGuid().ToString("N"));
    private readonly TimeSpan _delay = MainWindowViewModel.SaveDelay;
    private MainWindowViewModel? _window;

    public CopyChoicesTests()
    {
        Directory.CreateDirectory(_folder);
        AppSettings.FilePath = Path.Combine(_folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder, "Logs");
        BackupStore.BackupDirectory = Path.Combine(_folder, "Backups");
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
    }

    public async ValueTask DisposeAsync()
    {
        MainWindowViewModel.SaveDelay = _delay;
        if (_window is not null)
        {
            await _window.InstallSearch;
            await _window.InstallCheck;
        }
        Directory.Delete(_folder, true);
    }

    private sealed class Answers(bool answer) : IWindowServices
    {
        public List<string> Asked { get; } = [];
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel)
        {
            Asked.Add(title + "\n" + message);
            return Task.FromResult(answer);
        }
        public void Open(string pathOrUrl) { }
        public Task ShowReportAsync(string text, string issuesPage) => Task.CompletedTask;
    }

    private const string MyFolder = "metadata/effects/my_poe1_boss", OtherFolder = "metadata/effects/my_poe2_boss";

    /// <summary>Settings with every kind of option changed in PoE 1, and other choices in PoE 2.</summary>
    private static void SaveBoth()
    {
        var settings = new AppSettings { Game = PoeGame.PoE1 };
        Save(PoeGame.PoE1, 3.1, MyFolder, "vignette", ["camera", "effects", "light"], "C:/no/PoE1/Content.ggpk");
        Save(PoeGame.PoE2, 1.7, OtherFolder, "desaturation", ["atlas-fog", "shadow"], "C:/no/PoE2/Content.ggpk");
        settings.Save();

        void Save(PoeGame game, double zoom, string folder, string off, string[] on, string path)
        {
            var patches = PatchCatalog.Create(game);
            patches.OfType<Camera>().Single().ZoomLevel = zoom;
            patches.OfType<PostProcess>().Single().Off.Add(off);
            patches.OfType<Effects>().Single().Kept.Add(folder);
            var uniques = patches.OfType<UniqueItems>().Single();
            uniques.Selected.Add("Only in " + game);
            var colors = patches.OfType<ColorMods>().Single();
            colors.Groups[0].Color = new Rgb((byte)(game == PoeGame.PoE1 ? 1 : 2), 0, 0);
            settings.For(game).CaptureFrom(patches, on);
            settings.For(game).Path = path;
        }
        // Only PoE 2 has an own minimap; PoE 1 is at the defaults, and that is copied too.
        var minimap = new Minimap { EdgeColor = new Rgb(9, 9, 9) };
        settings.For(PoeGame.PoE2).PatchSettings["minimap"] = minimap.SaveSettings()!;
    }

    private MainWindowViewModel Open(Answers answers) =>
        _window = new MainWindowViewModel(checkForUpdate: false, finder: null, checkOodle: () => null) { Window = answers };

    private static List<IPatch> Patches(PoeGame game)
    {
        var patches = PatchCatalog.Create(game);
        AppSettings.Load().For(game).ApplyTo(patches);
        return patches;
    }

    private static string? Options(PoeGame game, string id) => AppSettings.Load().For(game).PatchSettings.GetValueOrDefault(id)?.ToJsonString();

    private static string[] On(PoeGame game) => [.. AppSettings.Load().For(game).Selected!.Order(StringComparer.Ordinal)];

    [Fact]
    public async Task What_means_the_same_goes_along_and_the_rest_stays() // CG-2, CG-3, CG-5, CG-6
    {
        SaveBoth();
        string[] own = ["effects", "unique-items", "color-mods"];
        var before = own.Select(id => Options(PoeGame.PoE2, id)).ToArray();
        Assert.All(before, Assert.NotNull);
        var answers = new Answers(true);
        var window = Open(answers);

        await window.CopyChoicesCommand.ExecuteAsync(null);

        Assert.Equal(["atlas-fog", "camera", "effects", "light"], On(PoeGame.PoE2)); // Atlas Fog is only in PoE 2
        var patches = Patches(PoeGame.PoE2);
        Assert.Equal(3.1, patches.OfType<Camera>().Single().ZoomLevel);
        Assert.Equal(["vignette"], patches.OfType<PostProcess>().Single().Off);
        Assert.Null(Options(PoeGame.PoE2, "minimap"));
        Assert.Equal(before, own.Select(id => Options(PoeGame.PoE2, id)));
        Assert.Contains(OtherFolder, patches.OfType<Effects>().Single().Kept);
        Assert.Equal("C:/no/PoE2/Content.ggpk", AppSettings.Load().For(PoeGame.PoE2).Path);
        Assert.Equal(["camera", "effects", "light"], On(PoeGame.PoE1));
        Assert.Equal("Copy your choices to PoE 2?", answers.Asked.Single().Split('\n')[0]);
        Assert.Contains("3 patches", answers.Asked[0]);
        Assert.Equal((NoticeKind.Success, true), (window.Notice!.Kind, window.OffersCopyUndo));
    }

    [Fact]
    public async Task Without_a_yes_nothing_changes() // CG-4
    {
        SaveBoth();
        var before = File.ReadAllText(AppSettings.FilePath);
        var window = Open(new Answers(false));
        await window.CopyChoicesCommand.ExecuteAsync(null);
        Assert.Equal(before, File.ReadAllText(AppSettings.FilePath));
        Assert.False(window.HasCopy);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_click_brings_the_old_choices_back(bool afterSwitch) // CG-4
    {
        SaveBoth();
        string[] all = ["camera", "minimap", "post-process", "effects", "unique-items", "color-mods"];
        var (options, on) = (all.Select(id => Options(PoeGame.PoE2, id)).ToArray(), On(PoeGame.PoE2));
        var window = Open(new Answers(true));
        await window.CopyChoicesCommand.ExecuteAsync(null);
        if (afterSwitch)
        {
            window.IsPoe2 = true;
            Assert.False(window.OffersCopyUndo); // the menu still has it
            Assert.Equal(3.1, window.Groups.SelectMany(g => g.Items).Select(i => i.Patch).OfType<Camera>().Single().ZoomLevel);
        }
        Assert.True(window.HasCopy);

        window.UndoCopyCommand.Execute(null);

        Assert.Equal(on, On(PoeGame.PoE2));
        Assert.Equal(options, all.Select(id => Options(PoeGame.PoE2, id)));
        Assert.False(window.HasCopy);
        if (afterSwitch)
        {
            Assert.Equal(1.7, window.Groups.SelectMany(g => g.Items).Select(i => i.Patch).OfType<Camera>().Single().ZoomLevel);
            Assert.Equal(on, window.Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Id).Order(StringComparer.Ordinal));
        }
        Assert.Equal(3.1, Patches(PoeGame.PoE1).OfType<Camera>().Single().ZoomLevel);
    }

    [Fact]
    public async Task It_works_from_PoE_2_and_with_a_change_not_saved_yet() // CG-1
    {
        SaveBoth();
        var window = Open(new Answers(true));
        window.IsPoe2 = true;
        Assert.Equal("Copy my choices to PoE 1…", window.CopyText);
        window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "corpse").IsSelected = true;

        await window.CopyChoicesCommand.ExecuteAsync(null);

        Assert.Equal(["corpse", "shadow"], On(PoeGame.PoE1)); // PoE 1 has no Atlas Fog
        Assert.Equal(1.7, Patches(PoeGame.PoE1).OfType<Camera>().Single().ZoomLevel);
        Assert.Contains(MyFolder, Patches(PoeGame.PoE1).OfType<Effects>().Single().Kept);
    }

    [Fact]
    public async Task Not_while_a_patch_is_being_found_in_the_other_game()
    {
        SaveBoth();
        var settings = AppSettings.Load();
        settings.For(PoeGame.PoE2).Search = PatchSearch.Start("C:/no/PoE2/Content.ggpk", ["shadow", "atlas-fog"]);
        settings.Save();
        var on = On(PoeGame.PoE2);
        var answers = new Answers(true);
        var window = Open(answers);
        await window.CopyChoicesCommand.ExecuteAsync(null);
        Assert.Empty(answers.Asked);
        Assert.Equal(NoticeKind.Warning, window.Notice!.Kind);
        window.SaveSettings();
        Assert.Equal(on, On(PoeGame.PoE2));
    }

    [Fact]
    public void Every_patch_with_options_is_copied_or_left_out_on_purpose() // CG-3
    {
        string[] ofOneGame = ["color-mods", "monster-icons", "unique-items", "effects", "particles", "mtx"];
        foreach (var game in Enum.GetValues<PoeGame>())
            Assert.Equal(ChoiceCopy.WithOptions.Concat(ofOneGame).Order(StringComparer.Ordinal),
                PatchCatalog.Create(game).Where(p => p is IPatchSettings).Select(p => p.Id).Order(StringComparer.Ordinal));
    }
}
