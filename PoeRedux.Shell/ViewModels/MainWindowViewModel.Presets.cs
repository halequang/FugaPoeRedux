using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// Ready sets of patches. The PR rules are in docs/design/ui-ux-design.md, the QP rules in docs/product/parts.
public partial class MainWindowViewModel
{
    /// <summary>
    /// The owner chose these on 2026-12-23. No Particles, Effects or Corpses: they can hide what kills the player (PR-6).
    /// </summary>
    public static readonly IReadOnlyList<string> Balanced = ["camera", "minimap", "color-mods", "monster-icons", "shadow", "delirium"];

    public static readonly IReadOnlyList<string> InfoOnly = ["camera", "minimap", "color-mods", "monster-icons"];

    private bool _usingPreset;
    private Notice? _presetNotice;

    // How the window was before the preset, for Undo.
    private (string[] Selected, HashSet<string>? Own, Notice? Notice) _beforePreset;

    // Which one is active is never saved: it follows from the patches that are on (PR-4).
    public bool IsBalanced { get => IsActive(Balanced); set { if (value) UsePreset(Balanced, T("Balanced")); } }

    public bool IsInfoOnly { get => IsActive(InfoOnly); set { if (value) UsePreset(InfoOnly, T("Info Only")); } }

    /// <summary>The player's own patches: any that are on and are no preset.</summary>
    public bool IsCustom { get => SelectedCount > 0 && !IsBalanced && !IsInfoOnly; set { if (value) UseOwnPatches(); } }

    /// <summary>Whether Custom has patches to bring back (PR-3).</summary>
    public bool CanUseCustom => IsCustom || Items.Any(i => _settings.For(Game).Own?.Contains(i.Id) == true);

    public string BalancedTip => PresetTip(Balanced, T("Recommended."));

    public string InfoOnlyTip => PresetTip(InfoOnly, null);

    public string CustomTip => CanUseCustom ? T("Your own choice of patches") : T("Turn on patches yourself first.");

    public PresetCard BalancedCard => PresetCard.OfPreset(InGame(Balanced));

    public PresetCard InfoOnlyCard => PresetCard.OfPreset(InGame(InfoOnly));

    /// <summary>Counts what Custom would bring back, or what is on now (PB-3).</summary>
    public PresetCard CustomCard => PresetCard.OfOwn(IsCustom ? [.. Items.Where(i => i.IsSelected).Select(i => i.Id)] : InGame(_settings.For(Game).Own ?? []));

    private string[] InGame(IEnumerable<string> ids) => [.. ids.Where(id => Items.Any(i => i.Id == id))];

    // A patch that this game does not have is left out (QP-3).
    private IEnumerable<PatchItemViewModel> ItemsOf(IReadOnlyList<string> preset) => Items.Where(i => preset.Contains(i.Id));

    private bool IsActive(IReadOnlyList<string> preset) => SelectedCount > 0 && Items.All(i => i.IsSelected == preset.Contains(i.Id));

    private string PresetTip(IReadOnlyList<string> preset, Phrase? first)
    {
        var tip = T($"Turns on {Join(", ", ItemsOf(preset).Select(i => Known(i.Patch.Name)))}, and turns off the rest. Zoom, colors and other options stay.");
        return first is null ? tip : first + " " + tip;
    }

    private void UsePreset(IReadOnlyList<string> preset, Phrase name)
    {
        if (CanChoose && !IsActive(preset))
            Choose(preset, name);
    }

    private void UseOwnPatches()
    {
        if (CanChoose && !IsCustom && CanUseCustom)
            Choose(_settings.For(Game).Own!, T("Custom"));
    }

    private void Choose(IEnumerable<string> ids, Phrase name)
    {
        var settings = _settings.For(Game);
        string[] selected = [.. Items.Where(i => i.IsSelected).Select(i => i.Id)];
        // Two presets in a row: what was said before the first one comes back.
        _beforePreset = (selected, settings.Own, Notice is not null && Notice == _presetNotice ? _beforePreset.Notice : Notice);
        if (IsCustom)
            settings.Own = [.. selected]; // a second preset does not replace it (QP-2)
        TurnOnOnly(ids);
        // It never takes the place of something that the player has to act on.
        if (NeedsPlayer)
            return;
        Notice = _presetNotice = new Notice(NoticeKind.Success, GamePath.Trim().Length == 0 ? T($"{name} turned on. Now choose the game file.")
            : ApplyProblem is null && ApplyHighlighted ? T($"{name} turned on. Click Apply to put it into the game.")
            : T($"{name} turned on."));
    }

    private bool NeedsPlayer => Offer is StatusOffer.Report or StatusOffer.Replaced or StatusOffer.SwitchGame || State != InstallState.Known;

    private void TurnOnOnly(IEnumerable<string> ids)
    {
        var on = ids.ToHashSet(StringComparer.Ordinal);
        // The sets on the way are no choice, and a radio button that shows one would choose it.
        _usingPreset = true;
        try
        {
            foreach (var item in Items)
                item.IsSelected = on.Contains(item.Id);
        }
        finally { _usingPreset = false; }
        RefreshPresets();
        RefreshFilter();
        RefreshBasic();
    }

    /// <summary>Whether the last thing that happened is a preset or a level of Basic, which Undo takes back (PR-2).</summary>
    private bool CanUndoPreset => CanChoose && Notice is not null && Notice == _presetNotice;

    [RelayCommand]
    private void UndoPreset()
    {
        if (!CanUndoPreset)
            return;
        _settings.For(Game).Own = _beforePreset.Own;
        TurnOnOnly(_beforePreset.Selected);
        Notice = _beforePreset.Notice;
    }

    private void RefreshPresets()
    {
        if (_usingPreset)
            return;
        foreach (var name in (string[])[nameof(IsBalanced), nameof(IsInfoOnly), nameof(IsCustom), nameof(CanUseCustom), nameof(CustomTip), nameof(BalancedTip), nameof(InfoOnlyTip),
            nameof(BalancedCard), nameof(InfoOnlyCard), nameof(CustomCard)])
            OnPropertyChanged(name);
    }
}
