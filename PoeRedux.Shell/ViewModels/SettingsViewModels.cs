using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Nodes;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>The right-hand panel of a patch: its settings, or only its description when it has none.</summary>
public abstract partial class SettingsViewModel : ObservableObject
{
    protected SettingsViewModel(IPatch patch) => Patch = patch;

    public IPatch Patch { get; }
    public string Name => NameOf(Patch);
    public string Description => Known(Patch.Description);

    private protected static Phrase NameOf(IPatch patch) => Known(patch.Name);

    /// <summary>Shows every text again after the language changed. Panels with rows or stored texts do those too.</summary>
    public virtual void Retranslate() => OnPropertyChanged("");

    public virtual string Summary => "";

    /// <summary>The summary where "not applied yet" follows it: the tile has no room for more than a few words before that.</summary>
    public virtual string ShortSummary => Summary;

    // The options from before the last Reset, until another change makes them stale (UR-2). The panel lives
    // only as long as its game is shown and the app is open, so a game switch or a close drops it too.
    private JsonObject? _beforeReset;
    private bool _resetting;

    /// <summary>Whether the patch has options, and so a Reset button.</summary>
    public bool HasSettings => Patch is IPatchSettings;

    /// <summary>Whether the patch has options away from the defaults, or a Reset to take back (UR-1, UR-3).</summary>
    public bool CanReset => Patch is IPatchSettings settings && (_beforeReset is not null || settings.SaveSettings() is not null);

    /// <summary>The button says what a click does: there is no question before a Reset, because it can be undone (UR-4).</summary>
    public string ResetText => _beforeReset is null ? T("Reset") : T("Undo reset");

    /// <summary>A read of the game file that this panel started. Apply and Restore wait for it.</summary>
    public virtual Task Reading => Task.CompletedTask;

    /// <summary>Raised when a setting changes, so the row summary and the saved settings follow.</summary>
    public event EventHandler? Changed;

    protected void NotifyChanged()
    {
        // A panel's own Reload can set its fields again; only a change by the player ends the undo.
        if (!_resetting)
            _beforeReset = null;
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CanReset));
        OnPropertyChanged(nameof(ResetText));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Raised when a list from the game file was read. The player changed nothing, so an undo stays, and lost settings are
    /// not taken for replaced ones.
    /// </summary>
    public event EventHandler? ListRead;

    protected void NotifyListRead()
    {
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CanReset));
        ListRead?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Reset()
    {
        if (Patch is not IPatchSettings settings)
            return;
        var undo = _beforeReset;
        _resetting = true;
        try
        {
            if (undo is null)
            {
                _beforeReset = settings.SaveSettings();
                settings.ResetSettings();
            }
            else
            {
                // LoadSettings leaves options that the saved object does not name, so start from the defaults.
                _beforeReset = null;
                settings.ResetSettings();
                settings.LoadSettings(undo.DeepClone().AsObject());
            }
            Reload();
            NotifyChanged();
        }
        finally
        {
            _resetting = false;
        }
    }

    /// <summary>Whether Apply uses the patch. Its row sets this.</summary>
    [ObservableProperty]
    public partial bool IsOn { get; set; }

    /// <summary>Called when another panel is shown instead of this one.</summary>
    public virtual void Close() { }

    /// <summary>Reads every value back from the patch after it changed outside this view model.</summary>
    public abstract void Reload();

    /// <summary>A choice that needs the player's answer in this panel, for Basic to name it (BM-6), or null.</summary>
    internal virtual Phrase? Attention => null;

    /// <summary>Called after an Apply, which may have found that some choices are no longer in the game.</summary>
    public virtual void ShowGone() { }

    /// <summary>Called when <see cref="PartReport.NoteOf"/> may say something else: after an Apply, and when the next run starts.</summary>
    public virtual void ShowParts() { }

    /// <summary>Whether <see cref="LoadAsync"/> reads a list that can share one opening of the game file (OO-1).</summary>
    public virtual bool ReadsList => false;

    /// <summary>Loads game data when the panel opens or the game file changes.</summary>
    public virtual Task LoadAsync(string? path) => Task.CompletedTask;

    /// <summary>Called when the user comes back to the window while this panel is open: the game may have been updated.</summary>
    public virtual Task LookAgain(string path) => Task.CompletedTask;

    public static SettingsViewModel For(IPatch patch, IconCatalog catalog) => patch switch
    {
        ColorMods colorMods => new ColorModsViewModel(colorMods),
        Camera camera => new CameraViewModel(camera),
        Minimap minimap => new MinimapViewModel(minimap),
        MonsterIcons icons => new MonsterIconsViewModel(icons, catalog),
        UniqueItems items => new UniqueItemsViewModel(items, catalog),
        SwitchPatch switches => new SwitchesViewModel(switches),
        FolderSweepPatch folders => new FoldersViewModel(folders),
        _ => new InfoViewModel(patch),
    };
}

/// <summary>A patch without settings: only its notes show.</summary>
public sealed class InfoViewModel(IPatch patch) : SettingsViewModel(patch)
{
    public override void Reload() { }
}

public sealed partial class CameraViewModel : SettingsViewModel
{
    private readonly Camera _camera;

    public CameraViewModel(Camera camera) : base(camera)
    {
        _camera = camera;
        Zoom = camera.ZoomLevel;
    }

    public double Min => Camera.MinZoom;
    public double Max => Camera.MaxZoom;
    public override string Summary => T($"zoom {_camera.ZoomLevel.ToString("0.0", CultureInfo.InvariantCulture)}");

    [ObservableProperty]
    public partial double Zoom { get; set; }

    /// <summary>The zooms that one click sets, here and in Basic.</summary>
    public static readonly IReadOnlyList<double> QuickZooms = [1.2, 1.5, 1.8, 2.1, 2.4];

    /// <summary>Quick picks under the stepper.</summary>
    public IReadOnlyList<ZoomPresetViewModel> Presets =>
        [.. QuickZooms.Select((v, i) => new ZoomPresetViewModel(i, v, Math.Abs(v - Zoom) < 0.001, () => Zoom = v))];

    partial void OnZoomChanged(double value)
    {
        _camera.ZoomLevel = value;
        OnPropertyChanged(nameof(Presets));
        NotifyChanged();
    }

    public override void Reload() => Zoom = _camera.ZoomLevel;
}

/// <summary>One quick zoom pick: its value, whether it is the current zoom, and the command that sets it.</summary>
public sealed partial class ZoomPresetViewModel(int index, double value, bool isCurrent, Action pick)
{
    /// <summary>The column the pick stands in.</summary>
    public int Index { get; } = index;
    public string Text { get; } = value.ToString("0.0", CultureInfo.InvariantCulture);
    public bool IsCurrent { get; } = isCurrent;

    [RelayCommand]
    private void Pick() => pick();
}

public sealed partial class MinimapViewModel : SettingsViewModel
{
    private readonly Minimap _minimap;
    private bool _loading;

    public MinimapViewModel(Minimap minimap) : base(minimap)
    {
        _minimap = minimap;
        Reload();
    }

    public override string Summary => _minimap.IsDefault ? T("Default") : T("Custom");

    [ObservableProperty, NotifyPropertyChangedFor(nameof(BoundaryBrush))]
    public partial Color BoundaryColor { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BoundaryBrush))]
    public partial double BoundaryOpacityPercent { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(WalkableBrush))]
    public partial Color WalkableColor { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(WalkableBrush))]
    public partial double WalkableOpacityPercent { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EdgeBrush))]
    public partial Color EdgeColor { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EdgeBrush))]
    public partial double EdgeOpacityPercent { get; set; }

    public string? RevealNote => _minimap.Parts.NoteOf(Minimap.RevealPart) is { } note
        ? T($"Whole minimap: {note.Edit(text => char.ToLowerInvariant(text[0]) + text[1..])}") : null;
    public string? BoundaryNote => _minimap.Parts.NoteOf(Minimap.BoundaryPart);
    public string? FloorNote => _minimap.Parts.NoteOf(Minimap.FloorPart);
    public string? EdgesNote => _minimap.Parts.NoteOf(Minimap.EdgesPart);

    public override void ShowParts()
    {
        OnPropertyChanged(nameof(RevealNote));
        OnPropertyChanged(nameof(BoundaryNote));
        OnPropertyChanged(nameof(FloorNote));
        OnPropertyChanged(nameof(EdgesNote));
    }

    public IBrush WalkableBrush => new SolidColorBrush(WalkableColor, WalkableOpacityPercent / 100);
    public IBrush EdgeBrush => EdgeShade(EdgeColor, EdgeOpacityPercent / 100);

    // Like the game: each channel times EdgeGain and opacity, capped at 1, so colors wash out past ~10%.
    private static SolidColorBrush EdgeShade(Color color, double opacity)
    {
        double Light(byte value) => Math.Min(1, value / 255.0 * Minimap.EdgeGain * opacity);
        double r = Light(color.R), g = Light(color.G), b = Light(color.B);
        var peak = Math.Max(r, Math.Max(g, b));
        if (peak <= 0)
            return new SolidColorBrush(Colors.Transparent);
        byte Hue(double value) => (byte)Math.Round(value / peak * 255);
        return new SolidColorBrush(Color.FromRgb(Hue(r), Hue(g), Hue(b)), peak);
    }

    public IBrush BoundaryBrush => new SolidColorBrush(BoundaryColor, BoundaryOpacityPercent / 100);

    partial void OnBoundaryColorChanged(Color value) => Push();
    partial void OnBoundaryOpacityPercentChanged(double value) => Push();
    partial void OnWalkableColorChanged(Color value) => Push();
    partial void OnWalkableOpacityPercentChanged(double value) => Push();
    partial void OnEdgeColorChanged(Color value) => Push();
    partial void OnEdgeOpacityPercentChanged(double value) => Push();

    private void Push()
    {
        if (_loading)
            return;
        _minimap.BoundaryColor = new Rgb(BoundaryColor.R, BoundaryColor.G, BoundaryColor.B);
        _minimap.BoundaryOpacity = Math.Round(BoundaryOpacityPercent) / 100;
        _minimap.WalkableColor = new Rgb(WalkableColor.R, WalkableColor.G, WalkableColor.B);
        _minimap.WalkableOpacity = Math.Round(WalkableOpacityPercent) / 100;
        _minimap.EdgeColor = new Rgb(EdgeColor.R, EdgeColor.G, EdgeColor.B);
        _minimap.EdgeOpacity = Math.Round(EdgeOpacityPercent) / 100;
        NotifyChanged();
    }

    public override void Reload()
    {
        _loading = true;
        BoundaryColor = Color.FromRgb(_minimap.BoundaryColor.R, _minimap.BoundaryColor.G, _minimap.BoundaryColor.B);
        BoundaryOpacityPercent = Math.Round(_minimap.BoundaryOpacity * 100);
        WalkableColor = Color.FromRgb(_minimap.WalkableColor.R, _minimap.WalkableColor.G, _minimap.WalkableColor.B);
        WalkableOpacityPercent = Math.Round(_minimap.WalkableOpacity * 100);
        EdgeColor = Color.FromRgb(_minimap.EdgeColor.R, _minimap.EdgeColor.G, _minimap.EdgeColor.B);
        EdgeOpacityPercent = Math.Round(_minimap.EdgeOpacity * 100);
        _loading = false;
    }
}

/// <param name="changed">Called after the switch was turned on or off.</param>
public sealed partial class SwitchItemViewModel(PatchSwitch patchSwitch, SwitchPatch patch, Action changed) : ObservableObject, IIconRow
{
    public string Name => Known(patchSwitch.Name);
    public string Id => patchSwitch.Id;

    public bool IsOn
    {
        get => !patch.Off.Contains(patchSwitch.Id);
        set
        {
            if (value == IsOn)
                return;
            if (value) patch.Off.Remove(patchSwitch.Id);
            else patch.Off.Add(patchSwitch.Id);
            OnPropertyChanged();
            OnPropertyChanged(nameof(Note));
            changed();
        }
    }

    /// <summary>What the last Apply could not do for this switch. Nothing while it is off.</summary>
    public string? Note => IsOn ? patch.Parts.NoteOf(Id) : null;

    /// <summary>The icon this switch shows, for Monster Icons; null for switches without one.</summary>
    public IconPickerViewModel? Icon { get; init; }

    public void Retranslate()
    {
        OnPropertyChanged("");
        Icon?.Retranslate();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(Note));
        Icon?.Refresh();
    }
}

public sealed class SwitchesViewModel : SettingsViewModel
{
    public SwitchesViewModel(SwitchPatch patch) : base(patch)
    {
        Patch = patch;
        Switches = patch.Switches.Select(s => new SwitchItemViewModel(s, patch, NotifyChanged)).ToList();
    }

    public new SwitchPatch Patch { get; }
    /// <summary>Set in capitals, as section headings are.</summary>
    public string Header => Known(Patch.SwitchHeader).Edit(text => text.ToUpperInvariant());
    public IReadOnlyList<SwitchItemViewModel> Switches { get; }
    public override string Summary => T($"{Patch.OnSwitches.Count()} of {Patch.Switches.Count}");

    public override void Retranslate()
    {
        base.Retranslate();
        foreach (var s in Switches)
            s.Retranslate();
    }

    public override void ShowParts() => Reload();

    public override void Reload()
    {
        foreach (var s in Switches)
            s.Refresh();
    }
}

/// <summary>One row of the kept folders.</summary>
public sealed partial class KeptFolderViewModel(string folder, FoldersViewModel list) : ObservableObject
{
    public string Folder => folder;

    /// <summary>What players call it, or null for a row with only its path (FN-3).</summary>
    public string? Name => FolderNames.For(folder).Name is { } name ? Known(name) : null;

    public FolderGroup Group { get; } = FolderNames.For(folder).Group;

    /// <summary>False for a folder that was just removed and that the other patch still keeps.</summary>
    [ObservableProperty]
    public partial bool IsKept { get; set; }

    /// <summary>What the player should know: the folder is gone, or what the other patch does with it.</summary>
    public string? Note => Said;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNote), nameof(Note))]
    internal partial Phrase? Said { get; set; }

    /// <summary>The button next to the note, or null for none.</summary>
    public string? NoteAction => Action;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(NoteAction))]
    internal partial Phrase? Action { get; set; }

    public bool HasNote => Said is not null;

    public void Retranslate() => OnPropertyChanged("");

    [RelayCommand]
    private void Remove() => list.Remove(folder);

    /// <summary>Does in the other patch what was done here: keeps the folder, or stops keeping it.</summary>
    [RelayCommand]
    private void FollowInOther() => list.FollowInOther(folder);
}

/// <summary>The rows of one <see cref="FolderGroup"/>, or of the folders that this game does not have, under a heading that opens them.</summary>
public sealed partial class FolderGroupViewModel(FolderGroup? group) : ObservableObject
{
    /// <summary>Null for the folders that this game does not have.</summary>
    public FolderGroup? Group { get; } = group;
    public string Title => Group is { } known ? FolderNames.TitleOf(known) : T("Not in this game");
    public ObservableCollection<KeptFolderViewModel> Rows { get; } = [];

    /// <summary>How many of the rows are on the list. One that was just removed can still be shown.</summary>
    public int Count => Rows.Count(r => r.IsKept);

    /// <summary>The number for a screen reader.</summary>
    public string CountText => Count == 1 ? T("1 folder") : T($"{Count} folders");

    /// <inheritdoc cref="PatchItemViewModel.Retranslate"/>
    public void Retranslate() => OnPropertyChanged("");

    public bool HasRows => Rows.Count > 0;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    // Rows that asked for a decision when the group was last shown, so that it opens once for each and can be closed again.
    private HashSet<string> _noted = [];

    /// <summary>Takes over the rows of this group in their order, changing only those that differ.</summary>
    internal void Show(IReadOnlyList<KeptFolderViewModel> rows)
    {
        for (var i = Rows.Count - 1; i >= 0; i--)
        {
            if (!rows.Contains(Rows[i]))
                Rows.RemoveAt(i);
        }
        for (var i = 0; i < rows.Count; i++)
        {
            if (i < Rows.Count && Rows[i] == rows[i])
                continue;
            if (Rows.IndexOf(rows[i]) is >= 0 and var from)
                Rows.Move(from, i);
            else
                Rows.Insert(i, rows[i]);
        }
        var noted = rows.Where(r => r.HasNote).Select(r => r.Folder).ToHashSet(StringComparer.Ordinal);
        if (noted.Except(_noted).Any())
            IsOpen = true;
        _noted = noted;
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HasRows));
    }
}

/// <summary>The kept folders of a patch. Effects and Particles know each other: see <see cref="Pair"/>.</summary>
public sealed partial class FoldersViewModel : SettingsViewModel
{
    // Folders removed here that the other patch still keeps: their rows stay until the panel closes.
    private readonly HashSet<string> _removed = new(StringComparer.Ordinal);
    private FoldersViewModel? _other;

    public FoldersViewModel(FolderSweepPatch patch) : base(patch)
    {
        Patch = patch;
        Reload();
    }

    public new FolderSweepPatch Patch { get; }
    public ObservableCollection<KeptFolderViewModel> Kept { get; } = [];

    /// <summary>The rows of <see cref="Kept"/> by what they show (FN-1).</summary>
    public IReadOnlyList<FolderGroupViewModel> FolderGroups { get; } = [.. Enum.GetValues<FolderGroup>().Select(g => new FolderGroupViewModel(g))];

    /// <summary>The built-in folders that match nothing in this game, apart from the others (LF-1).</summary>
    public FolderGroupViewModel Missing { get; } = new(null);

    public IReadOnlyList<FolderGroupViewModel> Sections => [.. FolderGroups, Missing];

    // What the last read of the game says, or else the last Apply. A gone folder is not missing: it needs a decision.
    private bool IsMissing(string folder, IReadOnlySet<string>? read) =>
        !Patch.HidesOnly && Patch.IsDefaultChoice(folder) && !IsGone(folder) && (read?.Contains(folder) ?? Patch.Memory.IsAbsent(folder));

    /// <summary>What to say about a list that was not compared with the game yet, or null.</summary>
    public string? CheckNote => Patch.HidesOnly || _source?.Path is null || _source.MissingIn(Patch) is not null ? null
        : _source.IsReading ? T("Reading the folders of the game. This takes a few seconds…")
        : _source.Error is { } error ? T($"Cannot read the folders of the game: {error}")
        : Missing.HasRows || !Patch.Kept.Any(Patch.IsDefaultChoice) || Patch.Kept.Any(Patch.Memory.WasFound) ? null
        : T("Some of these may not be in this game.");
    public bool CanCheck => CheckNote is not null && !_source!.IsReading;

    /// <summary>Reads which of the folders the game has. Only on a click: it takes seconds (FS-8).</summary>
    [RelayCommand]
    private void Check()
    {
        _source?.Retry();
        _source?.For(Patch);
        Refresh();
    }

    // A short list is open from the start. In a long one only Other is, where the player's own folders are.
    private void OpenGroups()
    {
        const int shortList = 12;
        foreach (var group in FolderGroups)
            group.IsOpen = Kept.Count <= shortList || group.Group == FolderGroup.Other;
        Missing.IsOpen = false;
    }

    /// <summary>The folders on the list, without those that this game does not have (LF-3).</summary>
    public int KeptCount => Patch.Listed.Count - Missing.Count;
    public string Root => Patch.Root + "/";
    public override string Summary => !HasChoices ? T($"{KeptCount} kept")
        : Patch.HidesOnly ? Patch.Hidden.Count switch { 0 => T("hides nothing"), 1 => T("hides 1 folder"), var count => T($"hides {count} folders") }
        : Patch.Choice == KeptChoice.Custom ? T($"Custom, {KeptCount} kept")
        : Patch.Choice == KeptChoice.Safe ? T("Safe") : T("Clean");

    /// <summary>Whether the patch offers Clean, Safe and Custom.</summary>
    public bool HasChoices => Patch.SafeKept.Count > 0;

    // The player's own list, so that a click on Custom brings it back after Clean, Safe or Reset (EP-7).
    // It lives as long as the panel, like the undo of a Reset.
    private string[]? _custom;

    public bool IsClean { get => Patch.Choice == KeptChoice.Clean; set => Choose(value, KeptChoice.Clean); }
    public bool IsSafe { get => Patch.Choice == KeptChoice.Safe; set => Choose(value, KeptChoice.Safe); }
    public bool IsCustom { get => Patch.Choice == KeptChoice.Custom; set => Choose(value, KeptChoice.Custom); }

    public bool IsOnly { get => Patch.Choice == KeptChoice.Only; set => Choose(value, KeptChoice.Only); }

    /// <summary>Custom needs a list: the one in use, or the last one before another choice.</summary>
    public bool CanCustom => _custom is not null;

    public string ChoiceText => Patch.Choice switch
    {
        KeptChoice.Clean => T("Hides the most. The folders below are left as they are."),
        KeptChoice.Safe => T("Also shows attacks and modifiers of monsters. This can cost frames per second."),
        KeptChoice.Only when Patch.NothingChosen => T("Nothing is hidden yet. Find a folder below and hide it."),
        KeptChoice.Only => T("Hides only the folders below. Everything else stays as it is."),
        _ => T("Your own list. After Clean or Safe, Custom brings it back until you close PoE Redux."),
    };

    /// <summary>With Safe here and Clean in the other patch, half of what monsters cast is still hidden.</summary>
    public string? SafeNote => Safe;

    private Phrase? Safe => Patch.Choice == KeptChoice.Safe && OtherIsClean ? T($"{_other!.Name} is on Clean and still hides part of them.") : null;
    public string SafeAction => T($"Use Safe in {_other?.Name} too");

    private bool OtherIsClean => _other is { IsOn: true, Patch.Choice: KeptChoice.Clean };

    /// <summary>The game draws one effect from the files of both patches, so one alone hides half of it.</summary>
    public string? OnlyNote => Only;

    private Phrase? Only => !Patch.HidesOnly || _other is null ? null
        : !_other.IsOn ? T($"{_other.Name} is off, so its part of these effects stays.")
        : !_other.Patch.HidesOnly ? T($"{_other.Name} still hides everything except its own list.")
        : null;
    public string? OnlyAction => OnlyNote is null || _other!.Patch.HidesOnly ? null : T($"Hide only these in {_other.Name} too");

    /// <summary>Adds the folders to the other list and uses it. What was on that list stays (HO-2).</summary>
    [RelayCommand]
    private void OnlyInOther()
    {
        if (_other is null)
            return;
        _other.Patch.Hidden.UnionWith(Patch.Hidden.Where(_other.Patch.CanHaveFilesIn));
        _other.Choose(true, KeptChoice.Only);
    }

    // The other patch while both lists mean the same. Otherwise a folder to hide would land among those it keeps.
    private FoldersViewModel? Peer => _other?.Patch.HidesOnly == Patch.HidesOnly ? _other : null;

    [RelayCommand]
    private void SafeInOther() => _other?.Choose(true, KeptChoice.Safe);

    private void Choose(bool chosen, KeptChoice choice)
    {
        // A radio button also reports that it was switched off.
        if (!chosen || choice == Patch.Choice)
            return;
        if (choice != KeptChoice.Custom)
        {
            Patch.Choice = choice;
        }
        else if (_custom is not null)
        {
            Patch.HidesOnly = false;
            Patch.Kept.Clear();
            Patch.Kept.UnionWith(_custom);
        }
        _removed.Clear();
        Search();
        Refresh();
        OpenGroups();
        NotifyChanged();
    }

    /// <summary>Lets the panels of two patches that draw the same effects keep a folder in both.</summary>
    public static void Pair(IEnumerable<SettingsViewModel> panels)
    {
        var folders = panels.OfType<FoldersViewModel>().ToList();
        var source = new FolderSource(folders.ConvertAll(f => f.Patch));
        foreach (var panel in folders)
        {
            panel._source = source;
            source.Read += (_, _) =>
            {
                panel.Search();
                panel.Refresh();
            };
        }
        foreach (var panel in folders)
        {
            if (folders.Find(f => f.Patch.Id == panel.Patch.PartnerId) is not { } other)
                continue;
            panel._other = other;
            other.Changed += (_, _) => panel.Refresh();
            other.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IsOn))
                    panel.Refresh();
            };
            panel.Refresh();
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyPropertyChangedFor(nameof(WrongList), nameof(ShowAlso), nameof(CanAlso))]
    public partial string NewFolder { get; set; } = "";

    // The folders of the game, shared with the other panels. Null for a panel on its own, as in tests.
    private FolderSource? _source;

    public override Task Reading => _source?.Reading ?? Task.CompletedTask;

    /// <summary>Whether the panel shows what the search found instead of the kept folders.</summary>
    public bool IsSearching => _source is not null && Typed.Length > 0;

    public string ListTitle => IsSearching ? T("FOLDERS IN THE GAME") : Patch.HidesOnly ? T("HIDDEN FOLDERS") : T("KEPT FOLDERS");
    public string ListCount => !IsSearching ? $"{KeptCount}" : _source!.For(Patch) is null ? "" : T($"{_matches.Count:N0}");

    private IReadOnlyList<GameFolder> _matches = [];

    /// <summary>The first folders the search found.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FoundFolderViewModel> Found { get; set; } = [];

    /// <summary>Why the list is empty, or how many it leaves out.</summary>
    public string? SearchNote => Searched;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(SearchNote))]
    private partial Phrase? Searched { get; set; }

    partial void OnNewFolderChanged(string value) => Search();

    [RelayCommand]
    private void ClearSearch() => NewFolder = "";

    private void Search()
    {
        var folders = IsSearching ? _source!.For(Patch) : null;
        _matches = folders is null ? [] : GameFolders.Find(folders, Typed);
        Found = _matches.Take(GameFolders.MaxShown).Select(f => new FoundFolderViewModel(f, this) { KeptBy = Patch.ListedBy(f.Path) }).ToArray();
        Searched = !IsSearching ? null
            : _source!.Path is null ? T("Choose the game file to search its folders. A full path can be added without it.")
            : _source.Error is { } error ? T($"Cannot read the folders of the game: {error}")
            : folders is null ? T("Reading the folders of the game. This takes a few seconds…")
            : _matches.Count == 0 ? T($"{NameOf(Patch)} has no files in a folder like this.") + MatchesInOther()
            : _matches.Count > Found.Count ? T($"And {_matches.Count - Found.Count:N0} more. Another word makes the list shorter.")
            : null;
        foreach (var name in (string[])[nameof(IsSearching), nameof(ListTitle), nameof(ListCount)])
            OnPropertyChanged(name);
    }

    private Phrase MatchesInOther() =>
        _other is not null && _source!.For(_other.Patch) is { } folders && GameFolders.Find(folders, Typed).Count is > 0 and var count
            ? " " + T($"{NameOf(_other.Patch)} has {count:N0}.") : Phrase.Empty;

    /// <summary>The files of the same folder in the other patch, as text to add to the own number.</summary>
    internal Phrase CountInOther(string folder) =>
        _other is not null && _source?.For(_other.Patch)?.FirstOrDefault(f => f.Path == folder) is { } same
            ? T($", {same.Files:N0} in {NameOf(_other.Patch)}") : Phrase.Empty;

    public override Task LoadAsync(string? path)
    {
        if (_source is not null)
        {
            _source.Path = path;
            _source.Retry();
            Search();
            Refresh();
        }
        return Task.CompletedTask;
    }

    /// <summary>Whether Add also keeps the folder in the other patch.</summary>
    [ObservableProperty]
    public partial bool AddToBoth { get; set; } = true;

    public string AlsoText => T($"Also in {_other?.Name}");
    public bool ShowAlso => Peer is not null && WrongList is null;
    public bool CanAlso => !Typed.StartsWith(Root, StringComparison.Ordinal) || _other?.Patch.CanHaveFilesIn(Typed) == true;

    /// <summary>Says so when the typed folder has files of the other patch only.</summary>
    public string? WrongList => _other is not null && !Patch.CanHaveFilesIn(Typed) && _other.Patch.CanHaveFilesIn(Typed)
        ? T($"{Name} has no files there. Add it in {_other.Name}.")
        : null;

    // The game's paths are in lowercase with '/'; a pasted one may not be.
    private string Typed => NewFolder.Trim().Replace('\\', '/').TrimEnd('/').ToLowerInvariant();

    private bool CanAdd() => Typed.Length > Root.Length && Patch.CanHaveFilesIn(Typed) && !Patch.Listed.Contains(Typed);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        var folder = Typed;
        NewFolder = "";
        Keep(folder);
    }

    /// <summary>Puts a folder on the list in use, and on that of the other patch when the box says so. A search stays open, to choose more.</summary>
    internal void Keep(string folder)
    {
        Patch.Listed.Add(folder);
        _removed.Remove(folder);
        if (AddToBoth && Peer is { } other && other.Patch.CanHaveFilesIn(folder))
            other.Set(folder, keep: true);
        Refresh();
        FolderGroups.Single(g => g.Group == FolderNames.For(folder).Group).IsOpen = true; // to see where it went
        NotifyChanged();
    }

    internal void Remove(string folder)
    {
        Patch.Listed.Remove(folder);
        if (Peer?.Patch.Listed.Contains(folder) == true)
            _removed.Add(folder);
        Refresh();
        NotifyChanged();
    }

    internal void FollowInOther(string folder) => Peer?.Set(folder, keep: Patch.Listed.Contains(folder));

    // A change made from the other panel, which refreshes itself through Changed.
    private void Set(string folder, bool keep)
    {
        if (keep ? !Patch.Listed.Add(folder) : !Patch.Listed.Remove(folder))
            return;
        Refresh();
        NotifyChanged();
    }

    /// <summary>How many kept folders the game no longer has, or null when none.</summary>
    public string? GoneText => Gone;

    private Phrase? Gone => Patch.HidesOnly ? GoneFolders.Count() switch
    {
        0 => null,
        1 => T("1 hidden folder is no longer in the game"),
        var count => T($"{count} hidden folders are no longer in the game"),
    } : GoneFolders.Count() switch
    {
        0 => null,
        1 => T("1 kept folder is no longer in the game"),
        var count => T($"{count} kept folders are no longer in the game"),
    };

    internal override Phrase? Attention => Gone ?? Safe ?? Only;

    private IEnumerable<string> GoneFolders => Patch.Listed.Where(Patch.Memory.IsGone);

    /// <summary>What taking a folder off the list means.</summary>
    public string StopText => Patch.HidesOnly ? T("Stop hiding") : T("Stop keeping");

    [RelayCommand]
    private void RemoveGone()
    {
        foreach (var folder in GoneFolders.ToList())
            Remove(folder);
    }

    public override void ShowGone() => Refresh();

    /// <summary>What a search can look for, with the folder that all of them are in.</summary>
    public string FindTip => T($"Words from the path, or a full path that starts with {Root}");

    public override void Retranslate()
    {
        base.Retranslate();
        foreach (var group in Sections)
            group.Retranslate();
        foreach (var row in Kept)
            row.Retranslate();
        Search();
    }

    public override void Close()
    {
        _removed.Clear();
        Refresh();
    }

    public override void Reload()
    {
        _removed.Clear();
        Refresh();
        OpenGroups();
    }

    // Changes only the rows that differ, so that the list stays where the player scrolled it.
    private void Refresh()
    {
        if (Patch.KeptAs == KeptChoice.Custom)
            _custom = [.. Patch.Kept];
        _removed.RemoveWhere(f => Patch.Listed.Contains(f) || Peer?.Patch.Listed.Contains(f) != true);
        // Folders that are gone come first: they need a decision.
        var folders = Patch.Listed.Concat(_removed).OrderByDescending(IsGone).ThenBy(f => f, StringComparer.Ordinal).ToList();
        var shown = folders.ToHashSet(StringComparer.Ordinal);
        for (var i = Kept.Count - 1; i >= 0; i--)
        {
            if (!shown.Contains(Kept[i].Folder))
                Kept.RemoveAt(i);
        }
        for (var i = 0; i < folders.Count; i++)
        {
            if (i == Kept.Count || Kept[i].Folder != folders[i])
            {
                if (Kept.FirstOrDefault(k => k.Folder == folders[i]) is { } row)
                    Kept.Move(Kept.IndexOf(row), i);
                else
                    Kept.Insert(i, new KeptFolderViewModel(folders[i], this));
            }
            Describe(Kept[i]);
        }
        var read = _source?.MissingIn(Patch);
        var rows = Kept.ToLookup(r => IsMissing(r.Folder, read) ? (FolderGroup?)null : r.Group);
        foreach (var group in Sections)
            group.Show([.. rows[group.Group]]);
        foreach (var row in Found)
            row.KeptBy = Patch.ListedBy(row.Folder);
        OnPropertyChanged(nameof(KeptCount));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CheckNote));
        OnPropertyChanged(nameof(CanCheck));
        OnPropertyChanged(nameof(ListCount));
        OnPropertyChanged(nameof(GoneText));
        foreach (var name in (string[])[nameof(IsClean), nameof(IsSafe), nameof(IsCustom), nameof(IsOnly), nameof(CanCustom), nameof(ChoiceText), nameof(SafeNote),
            nameof(OnlyNote), nameof(OnlyAction), nameof(ListTitle), nameof(StopText), nameof(ShowAlso)])
            OnPropertyChanged(name);
    }

    private bool IsGone(string folder) => Patch.Listed.Contains(folder) && Patch.Memory.IsGone(folder);

    private void Describe(KeptFolderViewModel row)
    {
        row.IsKept = Patch.Listed.Contains(row.Folder);
        (row.Said, row.Action) = (null, null);
        if (IsGone(row.Folder))
        {
            row.Said = T("No longer in the game.");
            return;
        }
        if (Peer is not { } other)
            return;
        var name = NameOf(other.Patch);
        // Both are named after what they hide, so the name is also the word for it.
        var things = name.Edit(text => text.ToLowerInvariant());
        if (!row.IsKept)
            (row.Said, row.Action) = (Patch.HidesOnly ? T($"Still hidden in {name}.") : T($"Still kept in {name}."), T($"Also stop in {name}"));
        else if (Patch.HidesOnly)
        {
            if (ShownByOther(row.Folder))
                (row.Said, row.Action) = (T($"{name} still shows its {things}."), T($"Hide in {name}"));
        }
        else if (HiddenByOther(row.Folder))
            (row.Said, row.Action) = (T($"{name} still hides its {things}."), T($"Keep in {name}"));
    }

    private bool ShownByOther(string folder) =>
        _other is { IsOn: true } && _other.Patch.CanHaveFilesIn(folder) && _other.Patch.LeavesAlone(folder);

    // Only for folders the player added: the built-in lists differ in places on purpose, and SafeNote speaks for Safe.
    private bool HiddenByOther(string folder) =>
        _other is { IsOn: true } && _other.Patch.CanHaveFilesIn(folder) && !_other.Patch.LeavesAlone(folder)
        && !Patch.DefaultKept.Contains(folder) && !(SafeNote is not null && Patch.SafeKept.Contains(folder));
}
