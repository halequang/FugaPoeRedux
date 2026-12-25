using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using System.Collections.ObjectModel;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

public sealed partial class ModGroupViewModel : ObservableObject
{
    private readonly ModColorGroup _group;
    private readonly Action _changed;

    public ModGroupViewModel(ModColorGroup group, Action changed)
    {
        _group = group;
        _changed = changed;
        Color = ToColor(group.Color);
    }

    public string Id => _group.Id;
    public string Name => Known(_group.Id);

    /// <summary>For a screen reader: what the button of the group changes.</summary>
    public string ColorName => T($"{Name} color");

    public void Retranslate() => OnPropertyChanged("");

    [ObservableProperty]
    public partial Color Color { get; set; }

    [ObservableProperty]
    public partial int Count { get; set; }

    public IBrush Brush => new SolidColorBrush(Color);

    partial void OnColorChanged(Color value)
    {
        _group.Color = new Rgb(value.R, value.G, value.B);
        OnPropertyChanged(nameof(Brush));
        _changed();
    }

    public void Reload() => Color = ToColor(_group.Color);

    private static Color ToColor(Rgb rgb) => Color.FromRgb(rgb.R, rgb.G, rgb.B);
}

public sealed partial class ModLineViewModel : ObservableObject
{
    private static readonly IBrush ModBlue = new SolidColorBrush(Color.Parse("#8888FF"));
    private readonly ColorModsViewModel _owner;

    public ModLineViewModel(ModLine line, ColorModsViewModel owner)
    {
        Line = line;
        _owner = owner;
    }

    public ModLine Line { get; }
    public string Key => Line.Key;
    public string Text => Line.Text;
    public string Category => Line.Category;
    public bool IsNew => _owner.Patch.Listed.IsNew(Key);

    /// <summary>For a screen reader, which does not read the mark beside the text.</summary>
    public string SpokenText => IsNew ? T($"New: {Text}") : Text;

    private ModLineChoice Choice => _owner.Patch.ChoiceFor(Line.Key);

    public bool IsOn
    {
        get => Choice.Enabled;
        set
        {
            if (value == IsOn)
                return;
            _owner.Patch.Choices[Line.Key] = Choice with { Enabled = value };
            Refresh();
            _owner.LineChanged();
        }
    }

    public ModGroupViewModel Group
    {
        get => _owner.Groups.First(g => g.Id == Choice.Group);
        set
        {
            if (value is null || value.Id == Choice.Group)
                return;
            _owner.Patch.Choices[Line.Key] = new ModLineChoice(true, value.Id);
            Refresh();
            _owner.LineChanged();
        }
    }

    public string GroupText => T($"Group: {Group.Name}");

    /// <summary>For a screen reader: a click on the line shows it in the preview.</summary>
    public string ShowName => T($"Show {Text}");

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void SetGroup(ModGroupViewModel group) => Group = group;

    /// <summary>The color the game will print this line in after Apply.</summary>
    public IBrush Brush => IsOn ? Group.Brush : ModBlue;


    public IReadOnlyList<ModGroupViewModel> Groups => _owner.Groups;

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(Group));
        OnPropertyChanged(nameof(GroupText));
        OnPropertyChanged(nameof(ShowName));
        OnPropertyChanged(nameof(Brush));
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(SpokenText));
    }
}

/// <summary>A colored line that the game no longer has. Its text is gone with it, so its key stands for it.</summary>
public sealed partial class GoneLineViewModel(string key, ColorModsViewModel owner)
{
    public string Key => key;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void Remove() => owner.RemoveGoneLines([key]);
}

public sealed class ModCategoryViewModel(string title, IReadOnlyList<ModLineViewModel> lines)
{
    /// <summary>Set in capitals, as section headings are.</summary>
    public string Title { get; } = Known(title).Edit(text => text.ToUpperInvariant());
    public IReadOnlyList<ModLineViewModel> Lines { get; } = lines;
}

public enum LineFilter
{
    All,
    Colored,
    NotColored,
    New,
}

public sealed partial class ColorModsViewModel : BulkViewModel
{
    private (string Path, DateTime Modified)? _source;
    private int _version;

    public ColorModsViewModel(ColorMods patch) : base(patch)
    {
        Patch = patch;
        Groups = patch.Groups.Select(g => new ModGroupViewModel(g, GroupChanged)).ToList();
        ItemName = patch.Game == PoeGame.PoE2 ? "Waystone (Tier 15)" : "Cemetery Map";
        TierLine = patch.Game == PoeGame.PoE2 ? "Waystone Tier: 15" : "Map Tier: 16";
        ShowColors();
        Rebuild();
    }

    public new ColorMods Patch { get; }
    public IReadOnlyList<ModLineViewModel> Lines { get; private set; } = [];
    public IReadOnlyList<ModGroupViewModel> Groups { get; }

    /// <summary>What the row of chips shows: each group, then this panel for the color sets.</summary>
    public IReadOnlyList<object> Chips => [.. Groups, this];

    public ObservableCollection<ModCategoryViewModel> Categories { get; } = [];
    public ObservableCollection<ModLineViewModel> PreviewLines { get; } = [];

    /// <summary>
    /// The item the preview imitates. PoE 2 names waystones by tier; PoE 1 maps carry an area name, and Cemetery Map is
    /// one of the game's map bases.
    /// </summary>
    public string ItemName { get; }

    public string TierLine { get; }

    public int ColoredLines => Lines.Count == 0 ? Patch.Choices.Values.Count(c => c.Enabled) : Lines.Count(l => l.IsOn);

    // As ColoredLines: before the game is read, the choices count.
    private int DangerousLines => Lines.Count == 0
        ? Patch.Choices.Values.Count(c => c is { Enabled: true, Group: ModColorDefaults.Dangerous })
        : Lines.Count(l => l.IsOn && l.Group.Id == ModColorDefaults.Dangerous);

    public override string Summary => DangerousLines is > 0 and var dangerous ? T($"{ColoredLines} lines · {dangerous} dangerous") : ShortSummary;
    public override string ShortSummary => T($"{ColoredLines} lines");

    public IReadOnlyList<LineFilter> Filters { get; } = Enum.GetValues<LineFilter>();

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial LineFilter Filter { get; set; }

    [ObservableProperty]
    public partial ModLineViewModel? SelectedLine { get; set; }

    [ObservableProperty]
    public partial bool HasNoMatches { get; set; }

    public string EmptyMessage => WhyEmpty;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(EmptyMessage))]
    private partial Phrase WhyEmpty { get; set; } = T("Choose the game file to load mods.");

    public override bool ReadsList => true;

    private Task _reading = Task.CompletedTask;
    public override Task Reading => _reading;

    public override Task LoadAsync(string? path)
    {
        var source = path is null ? ((string, DateTime)?)null : (path, GameLists.TimeOf(path));
        if (source == _source)
            return _reading;
        // The lines of the same game stay until the new ones are there (OO-5).
        var keep = path is not null && path == _source?.Path && Lines.Count > 0;
        _source = source;
        return _reading = ReadAsync(path, keep, ++_version);
    }

    private async Task ReadAsync(string? path, bool keep, int version)
    {
        WhyEmpty = path is null ? T("Choose the game file to load mods.") : T("Reading mod lines…");
        if (!keep)
        {
            SetLines([]);
            ShowGone(); // the undo of a bulk change goes with the lines
        }
        if (path is null)
            return;
        try
        {
            var catalog = await Patch.ReadCatalogAsync(path);
            if (version != _version)
                return;
            WhyEmpty = T("No mod line matches.");
            ShowLines(catalog);
        }
        catch (Exception e)
        {
            if (version != _version)
                return;
            _source = null;
            if (keep)
                SetLines([]);
            WhyEmpty = T($"Cannot read mod lines: {Of(e)}");
        }
    }

    /// <summary>Colored lines that an Apply no longer found, unless the list has them again.</summary>
    public IReadOnlyList<GoneLineViewModel> GoneLines =>
        [.. Patch.GoneLines.Except(Lines.Select(l => l.Key), StringComparer.Ordinal).Select(k => new GoneLineViewModel(k, this))];

    public bool HasGoneLines => GoneLines.Count > 0;

    internal override Phrase? Attention => GoneLines.Count switch
    {
        0 => null,
        1 => T("1 colored line is no longer in the game"),
        var count => T($"{count} colored lines are no longer in the game"),
    };

    public override void ShowGone()
    {
        base.ShowGone();
        RefreshGone();
    }

    private void RefreshGone()
    {
        OnPropertyChanged(nameof(GoneLines));
        OnPropertyChanged(nameof(HasGoneLines));
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void RemoveAllGone() => RemoveGoneLines(GoneLines.Select(l => l.Key));

    internal void RemoveGoneLines(IEnumerable<string> keys)
    {
        foreach (var key in keys)
            Patch.Remove(key);
        ShowGone();
        OnPropertyChanged(nameof(ColoredLines));
        NotifyChanged();
    }

    /// <summary>Fills the list; tests do it without a game.</summary>
    public void ShowLines(IEnumerable<ModLine> lines) => SetLines(lines.Select(l => new ModLineViewModel(l, this)).ToArray());

    public int NewLines => Lines.Count(l => l.IsNew);
    public bool HasNewLines => NewLines > 0;
    public string NewLinesText => NewLines == 1 ? T("1 NEW LINE") : T($"{NewLines} NEW LINES");

    private void ShowNew()
    {
        foreach (var name in (string[])[nameof(NewLines), nameof(HasNewLines), nameof(NewLinesText)])
            OnPropertyChanged(name);
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void MarkAsSeen()
    {
        Patch.Listed.MarkSeen();
        ShowNew();
        // Its rows are gone now, and an empty list would look like a fault.
        if (Filter == LineFilter.New)
            Filter = LineFilter.All;
        LinesChanged();
    }

    private void SetLines(IReadOnlyList<ModLineViewModel> lines)
    {
        var selected = SelectedLine?.Key;
        Lines = lines;
        Patch.Listed.Look([.. lines.Select(l => l.Key)]);
        ShowNew();
        SelectedLine = selected is null ? null : lines.FirstOrDefault(l => l.Key == selected);
        OnPropertyChanged(nameof(Lines));
        OnPropertyChanged(nameof(ColoredLines));
        RefreshGone();
        Rebuild();
        NotifyListRead();
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void SelectLine(ModLineViewModel line) => SelectedLine = line;

    partial void OnSearchChanged(string value) => Rebuild();
    partial void OnFilterChanged(LineFilter value) => Rebuild();
    partial void OnSelectedLineChanged(ModLineViewModel? value) => RebuildPreview();

    // The player's own colors, so that a click on Custom brings them back after another set or a Reset (CC-5).
    // They live as long as the panel, like the undo of a Reset.
    private Rgb[]? _ownColors;
    private bool _settingColors;

    private bool Uses(Func<ModColorGroup, Rgb> set) => Patch.Groups.TrueForAll(g => g.Color == set(g));

    public bool IsStandard { get => Uses(g => g.DefaultColor); set => UseColors(value, [.. Patch.Groups.Select(g => g.DefaultColor)]); }
    public bool IsClear { get => Uses(g => g.ClearColor); set => UseColors(value, [.. Patch.Groups.Select(g => g.ClearColor)]); }
    public bool IsOwn { get => !IsStandard && !IsClear; set => UseColors(value, _ownColors); }
    public bool CanOwn => _ownColors is not null;

    /// <summary>The groups whose colors are easy to mix up, or null (CC-4).</summary>
    public string? CloseColors
    {
        get
        {
            var colors = Patch.Groups.Select(g => (Name: Known(g.Id), g.Color)).Append((Name: T("the game's own blue"), Color: ColorSight.GameBlue)).ToList();
            var pairs = colors.SelectMany((a, i) => colors.Skip(i + 1).Where(b => ColorSight.Difference(a.Color, b.Color) < ColorSight.Close)
                .Select(b => T($"{a.Name} and {b.Name}"))).ToList();
            return pairs.Count == 0 ? null : T($"Hard to tell apart: {Join(", ", pairs)}.");
        }
    }

    private void UseColors(bool chosen, Rgb[]? colors)
    {
        // A radio button also reports that it was switched off.
        if (!chosen || colors is null || Patch.Groups.Select(g => g.Color).SequenceEqual(colors))
            return;
        _settingColors = true;
        foreach (var (group, color) in Patch.Groups.Zip(colors))
            group.Color = color;
        foreach (var group in Groups)
            group.Reload();
        _settingColors = false;
        GroupChanged();
    }

    private void ShowColors()
    {
        if (IsOwn)
            _ownColors = [.. Patch.Groups.Select(g => g.Color)];
        foreach (var name in (string[])[nameof(IsStandard), nameof(IsClear), nameof(IsOwn), nameof(CanOwn), nameof(CloseColors)])
            OnPropertyChanged(name);
    }

    private void GroupChanged()
    {
        // Groups set their color while this view model is still being built.
        if (Groups is null || _settingColors)
            return;
        ShowColors();
        foreach (var line in Lines)
            line.Refresh();
        RebuildPreview();
        NotifyChanged();
    }

    internal void LineChanged()
    {
        OnPropertyChanged(nameof(ColoredLines));
        RebuildPreview();
        if (Filter != LineFilter.All)
            Rebuild();
        else
            CountShown();
        NotifyChanged();
    }

    private IEnumerable<ModLineViewModel> Shown => Categories.SelectMany(c => c.Lines);

    protected override Action SwitchShown(bool on) => SetShown(choice => choice with { Enabled = on });

    /// <summary>Moves every shown line to a group, which turns it on, as for one line (BS-2).</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void MoveShown(ModGroupViewModel group)
    {
        if (HasShown)
            Bulk(() => SetShown(_ => new ModLineChoice(true, group.Id)));
    }

    private Action SetShown(Func<ModLineChoice, ModLineChoice> edit)
    {
        // Null for a line without a choice of its own, so that the undo leaves none behind.
        var before = Shown.ToDictionary(l => l.Key, l => Patch.Choices.TryGetValue(l.Key, out var own) ? own : (ModLineChoice?)null, StringComparer.Ordinal);
        foreach (var key in before.Keys)
            Patch.Choices[key] = edit(Patch.ChoiceFor(key));
        LinesChanged();
        return () =>
        {
            foreach (var (key, choice) in before)
            {
                if (choice is { } own)
                    Patch.Choices[key] = own;
                else
                    Patch.Choices.Remove(key);
            }
            LinesChanged();
        };
    }

    private void LinesChanged()
    {
        foreach (var line in Lines)
            line.Refresh();
        LineChanged();
    }

    private void CountShown() => CountShown(Shown.Count(), Shown.Count(l => l.IsOn));

    private void Rebuild()
    {
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = Lines.Where(l =>
            Filter switch
            {
                LineFilter.Colored => l.IsOn,
                LineFilter.NotColored => !l.IsOn,
                LineFilter.New => l.IsNew,
                _ => true,
            }
            && words.All(w => l.Text.Contains(w, StringComparison.OrdinalIgnoreCase) || l.Key.Contains(w, StringComparison.OrdinalIgnoreCase)));
        Categories.Clear();
        foreach (var category in shown.GroupBy(l => l.Category))
            Categories.Add(new ModCategoryViewModel(category.Key, category.ToList()));
        HasNoMatches = Categories.Count == 0;
        CountShown();
        RebuildPreview();
    }

    // The tooltip preview: a red (Dangerous) line and a standard, uncolored one. A picked line takes the place of the
    // one like it: a colored pick replaces the red line, an uncolored pick the standard one.
    private void RebuildPreview()
    {
        foreach (var g in Groups)
            g.Count = Lines.Count(l => l.IsOn && l.Group == g);
        var colored = SelectedLine is { IsOn: true } ? SelectedLine
            : Lines.FirstOrDefault(l => l.IsOn && l.Group.Id == ModColorDefaults.Dangerous) ?? Lines.FirstOrDefault(l => l.IsOn);
        var plain = SelectedLine is { IsOn: false } ? SelectedLine : Lines.FirstOrDefault(l => !l.IsOn);
        PreviewLines.Clear();
        foreach (var line in new[] { colored, plain })
            if (line is not null)
                PreviewLines.Add(line);
    }

    public override void Retranslate()
    {
        base.Retranslate();
        foreach (var group in Groups)
            group.Retranslate();
        foreach (var line in Lines)
            line.Refresh();
        Rebuild(); // the headings
    }

    public override void Reload()
    {
        // All at once: half of a set is not the player's own.
        _settingColors = true;
        foreach (var group in Groups)
            group.Reload();
        _settingColors = false;
        ShowColors();
        foreach (var line in Lines)
            line.Refresh();
        OnPropertyChanged(nameof(ColoredLines));
        ShowGone();
        Rebuild();
    }
}
