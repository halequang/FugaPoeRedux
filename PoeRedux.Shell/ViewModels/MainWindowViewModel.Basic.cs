using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>A patch that Basic has no control for, or one that says something there. A click opens it in Advanced.</summary>
public sealed partial class AdvancedLinkViewModel(string text, Action open)
{
    public string Text => text;

    [RelayCommand]
    private void Open() => open();
}

// The window with four cards. The MO rules are in docs/design/ui-ux-design.md, the BM rules in docs/product/parts.
// Its controls are the rows of Advanced themselves: nothing here holds a choice of its own (MO-1, BM-2).
public partial class MainWindowViewModel
{
    /// <summary>The patches that hide something, which "Clearer screen" is about (MO-3). Black Screen is only for tests.</summary>
    public static readonly IReadOnlyList<string> Hiding =
        ["environment", "light", "shadow", "post-process", "delirium", "corpse", "particles", "effects", "mtx", "loading-screen"];

    /// <summary>The level "Clearer".</summary>
    public static readonly IReadOnlyList<string> Clearer = ["shadow", "delirium"];

    private static readonly string[] WithSwitch = ["camera", "minimap", "monster-icons", "monster-hp", "color-mods"];

    public bool IsBasic { get => _settings.Mode == UiMode.Basic; set => ChooseMode(value, UiMode.Basic); }
    public bool IsAdvanced { get => !IsBasic; set => ChooseMode(value, UiMode.Advanced); }

    // Also while the app works: it only changes what is shown (ST-4).
    private void ChooseMode(bool chosen, UiMode mode)
    {
        // A radio button also reports that it was switched off.
        if (!chosen || IsBasic == (mode == UiMode.Basic))
            return;
        _settings.Mode = mode;
        Filter(PatchFilter.All); // FT-5
        OnPropertyChanged(nameof(IsBasic));
        OnPropertyChanged(nameof(IsAdvanced));
        SaveWindowSoon();
    }

    /// <summary>Opens Advanced, with the row of this patch when one is given (BM-1).</summary>
    [RelayCommand]
    private void OpenAdvanced(PatchItemViewModel? item)
    {
        // Another row may read the game file, which a run is writing.
        if (item is not null && !IsBusy)
            Current = item;
        IsAdvanced = true;
    }

    private PatchItemViewModel? Row(string id) => Items.FirstOrDefault(i => i.Id == id);

    public PatchItemViewModel? CameraRow => Row("camera");
    public PatchItemViewModel? MinimapRow => Row("minimap");
    public PatchItemViewModel? IconsRow => Row("monster-icons");
    public PatchItemViewModel? LifeBarsRow => Row("monster-hp");
    public PatchItemViewModel? ColorsRow => Row("color-mods");

    // Zoom (MO-5). The ZP rules are in docs/product/redesign-additions.md.

    public const double LowestSliderZoom = 1.2, HighestSliderZoom = 3;

    private CameraViewModel? Zooming => CameraRow?.Settings as CameraViewModel;

    /// <summary>
    /// Where the slider stands. A higher zoom from Advanced stands at its end and stays: the slider then gives that end
    /// back, which is no choice of the player (ZP-4).
    /// </summary>
    public double SliderZoom
    {
        get => Math.Clamp(ShownZoom, LowestSliderZoom, HighestSliderZoom);
        set
        {
            if (Math.Abs(value - SliderZoom) > 0.049)
                ChooseZoom(Math.Round(value, 1));
        }
    }

    /// <summary>The zoom that Apply uses, also above the end of the slider.</summary>
    public double ShownZoom => Zooming?.Zoom ?? Camera.DefaultZoom;

    public string ZoomText => ShownZoom.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    public IReadOnlyList<ZoomPresetViewModel> Zooms => [.. CameraViewModel.QuickZooms.Select((v, i) =>
        new ZoomPresetViewModel(i, v, Math.Abs(v - ShownZoom) < 0.001, () => ChooseZoom(v)))];

    // The player who picks a zoom wants to see it in the game (ZP-6).
    private void ChooseZoom(double zoom)
    {
        if (!CanChoose || Zooming is not { } camera)
            return;
        camera.Zoom = zoom;
        CameraRow!.IsSelected = true;
    }

    // Color Mods (MO-6). Lines of the game keep its language (VI-3); the name of the group follows the window's.

    private ModGroupViewModel? Group(string id) => (ColorsRow?.Settings as ColorModsViewModel)?.Groups.FirstOrDefault(g => g.Id == id);

    public ModGroupViewModel? DangerousGroup => Group(ModColorDefaults.Dangerous);
    public ModGroupViewModel? GoodGroup => Group(ModColorDefaults.Good);
    public string DangerousLine => $"25% increased Monster Attack Speed ({DangerousGroup?.Name})";
    public string GoodLine => $"15% increased Quantity of Items found ({GoodGroup?.Name})";

    // Clearer screen (MO-3). As with the presets, the level follows from the patches that are on and is never saved.

    private IEnumerable<PatchItemViewModel> HidingOn => Items.Where(i => i.IsSelected && Hiding.Contains(i.Id));

    public bool IsShowAll { get => !HidingOn.Any(); set { if (value) ChooseLevel([], T("Show all")); } }

    public bool IsClearer
    {
        get => !IsShowAll && Items.Where(i => Hiding.Contains(i.Id)).All(i => i.IsSelected == Clearer.Contains(i.Id));
        set { if (value) ChooseLevel(Clearer, T("Clearer")); }
    }

    /// <summary>Only shows that Advanced was used: it cannot be chosen.</summary>
    public bool IsLevelCustom { get => !IsShowAll && !IsClearer; set { } }

    /// <summary>Whether something that a level is about is not in the game yet (MO-10).</summary>
    public bool LevelWaits => Items.Any(i => i.Waits && Clearer.Contains(i.Id)) || HidingOn.Any(i => i.Waits);

    private void ChooseLevel(IReadOnlyList<string> level, Phrase name)
    {
        if (!CanChoose || (level.Count == 0 ? IsShowAll : IsClearer))
            return;
        // Undo of a preset would take back this click too.
        if (CanUndoPreset)
            Notice = _beforePreset.Notice;
        var lost = HidingOn.Count(i => !Clearer.Contains(i.Id));
        var before = (Items.Where(i => i.IsSelected).Select(i => i.Id).ToArray(), _settings.For(Game).Own, Notice);
        TurnOnOnly(Items.Where(i => Hiding.Contains(i.Id) ? level.Contains(i.Id) : i.IsSelected).Select(i => i.Id).ToList());
        // Basic has no switch to bring these back, so it says so and offers Undo (BM-3).
        if (lost == 0 || NeedsPlayer)
            return;
        _beforePreset = before;
        Notice = _presetNotice = new Notice(NoticeKind.Success, lost == 1 ? T($"{name}: 1 more patch from Advanced was turned off.")
            : T($"{name}: {lost} more patches from Advanced were turned off."));
    }

    // What else is on, and what needs Advanced.

    private IEnumerable<PatchItemViewModel> Others => Items.Where(i => i.IsSelected && !WithSwitch.Contains(i.Id)
        && (IsLevelCustom || !Clearer.Contains(i.Id)));

    /// <summary>The patches that are on and have no control in Basic, by name (MO-2).</summary>
    public IReadOnlyList<AdvancedLinkViewModel> OthersOn => [.. Others.Select(i =>
    {
        Phrase text = i.Patch.Experimental ? T($"{Known(i.Patch.Name)} (Experimental)") : Known(i.Patch.Name);
        return new AdvancedLinkViewModel(i.Waits ? T($"{text} · not applied yet") : text, () => OpenAdvanced(i));
    })];

    public bool HasOthers => Others.Any();

    public bool OthersWarn => Others.Any(i => i.Patch.Experimental);

    /// <summary>What a patch that is on says in its panel and can only be answered there (BM-6).</summary>
    public IReadOnlyList<AdvancedLinkViewModel> NeedAdvanced => [.. Items.Where(i => i.IsSelected)
        .Select(i => (Item: i, Text: i.Patch.NothingChosen ? T("nothing chosen") : i.Settings.Attention))
        .Where(n => n.Text is not null)
        .Select(n => new AdvancedLinkViewModel(T($"{Known(n.Item.Patch.Name)}: {n.Text}"), () => OpenAdvanced(n.Item)))];

    public bool HasNeedAdvanced => NeedAdvanced.Count > 0;

    public string AllPatchesText => T($"Advanced: all {Items.Count()} patches");

    /// <summary>Whether Restore original can keep what the line about backups promises (MO-8).</summary>
    public bool HasUsableBackup => HasBackup && MissingFiles == 0 && State == InstallState.Known;

    private static readonly string[] BasicTexts =
    [
        nameof(CameraRow), nameof(MinimapRow), nameof(IconsRow), nameof(LifeBarsRow), nameof(ColorsRow), nameof(DangerousGroup), nameof(GoodGroup),
        nameof(DangerousLine), nameof(GoodLine), nameof(AllPatchesText),
    ];

    private static readonly string[] BasicState =
    [
        nameof(SliderZoom), nameof(ShownZoom), nameof(ZoomText), nameof(IsShowAll), nameof(IsClearer), nameof(IsLevelCustom), nameof(LevelWaits), nameof(OthersOn),
        nameof(HasOthers), nameof(OthersWarn), nameof(NeedAdvanced), nameof(HasNeedAdvanced), nameof(HasUsableBackup),
    ];

    private string _shownZoom = "";

    /// <summary>Shows the choices again after one changed.</summary>
    /// <param name="rows">Whether the rows are new ones, of another game.</param>
    private void RefreshBasic(bool rows = false)
    {
        // The sets on the way to a preset are no choice, and a radio button that shows one would choose it.
        if (_usingPreset)
            return;
        foreach (var name in rows ? BasicTexts.Concat(BasicState) : BasicState)
            OnPropertyChanged(name);
        // New buttons lose the focus of the keyboard, so only when they differ.
        if (_shownZoom != ZoomText || rows)
        {
            _shownZoom = ZoomText;
            OnPropertyChanged(nameof(Zooms));
        }
    }
}
