using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Patches;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

public enum UniqueFilter
{
    All,
    Selected,
    Unselected,
}

public sealed partial class UniqueItemsViewModel : BulkViewModel
{
    private readonly UniqueItems _items;
    private readonly IconCatalog _icons;
    private (string Path, DateTime Modified)? _source;
    private int _version;

    public UniqueItemsViewModel(UniqueItems items, IconCatalog icons) : base(items)
    {
        _items = items;
        _icons = icons;
        SharedIcon = new IconPickerViewModel(icons, T("Icon for all uniques"), () => items.Icon, icon =>
        {
            items.Icon = icon;
            IconsChanged();
        });
        _icons.Changed += Reload;
        CountShown();
    }

    public override string Summary => T($"{_items.Selected.Count} selected");

    /// <summary>The icon of every unique without one of its own (OI-1).</summary>
    public IconPickerViewModel SharedIcon { get; }

    public bool HasOwnIcons => _items.OwnIcons.Count > 0;

    /// <summary>How many uniques the icon for all does not change.</summary>
    public string OwnIconsText => _items.OwnIcons.Count == 1 ? T("1 has its own") : T($"{_items.OwnIcons.Count:N0} have their own");

    /// <summary>Takes the uniques' own icons away, so that all look the same (OI-2).</summary>
    [RelayCommand]
    private void UseForAll() => Bulk(() =>
    {
        var before = _items.OwnIcons.ToList();
        _items.RemoveOwnIcons();
        IconsChanged();
        return () =>
        {
            foreach (var (name, icon) in before)
                _items.SetIcon(name, icon);
            IconsChanged();
        };
    });

    private void IconsChanged()
    {
        RefreshIcons();
        NotifyChanged();
    }

    private void RefreshIcons()
    {
        foreach (var row in _missing.Concat(_rows))
            row.RefreshIcon();
        SharedIcon.Refresh();
        OnPropertyChanged(nameof(HasOwnIcons));
        OnPropertyChanged(nameof(OwnIconsText));
    }

    private UniqueCatalog? _catalog;
    private UniqueRow[] _missing = [];
    private UniqueRow[] _rows = [];

    /// <summary>Says how many selected items the game does not have, or null when it has them all.</summary>
    public string? MissingText => Missing;

    internal override Phrase? Attention => Missing;

    private Phrase? Missing => _missing.Count(row => row.IsOn) switch
    {
        0 => null,
        1 => T("1 selected unique is not available"),
        var count => T($"{count} selected uniques are not available"),
    };

    public IReadOnlyList<UniqueFilter> Filters { get; } = Enum.GetValues<UniqueFilter>();
    [ObservableProperty]
    public partial UniqueFilter Filter { get; set; }
    [ObservableProperty]
    public partial string ItemSearch { get; set; } = "";
    public string? CatalogNote => WhyEmpty;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CatalogNote))]
    private partial Phrase? WhyEmpty { get; set; } = T("Choose the game file to load items.");

    public IEnumerable<UniqueRow> Choices
    {
        get
        {
            var search = ItemSearch.Trim();
            return _missing.Concat(_rows).Where(row =>
                (Filter == UniqueFilter.All || row.IsOn == (Filter == UniqueFilter.Selected))
                && row.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        }
    }

    partial void OnFilterChanged(UniqueFilter value) => ChoicesChanged();
    partial void OnItemSearchChanged(string value) => ChoicesChanged();

    private void ChoicesChanged()
    {
        OnPropertyChanged(nameof(Choices));
        CountShown();
    }

    private void CountShown()
    {
        var shown = Choices.ToList();
        CountShown(shown.Count, shown.Count(row => row.IsOn));
    }

    protected override Action SwitchShown(bool on)
    {
        var changed = Choices.Where(row => row.IsOn != on).Select(row => row.Id).ToList();
        Switch(on);
        return () => Switch(!on);

        void Switch(bool to)
        {
            if (to) _items.Selected.UnionWith(changed);
            else _items.Selected.ExceptWith(changed);
            foreach (var row in _missing.Concat(_rows))
                row.Refresh();
            SelectionChanged();
        }
    }

    private void SelectionChanged()
    {
        if (Filter != UniqueFilter.All)
            ChoicesChanged();
        else
            CountShown();
        OnPropertyChanged(nameof(MissingText));
        NotifyChanged();
    }

    // Selected items the game does not have, so that they can be seen and turned off.
    private void FindMissing()
    {
        _missing = _catalog?.Missing(_items.Selected)
            .Select(name => Row(new UniqueChoice(name, [], false), " " + T("(not available in this game version)"))).ToArray() ?? [];
        OnPropertyChanged(nameof(MissingText));
        ChoicesChanged();
    }

    private UniqueRow Row(UniqueChoice choice, Phrase note) => new(choice, note, _items, _icons, SelectionChanged, IconsChanged);

    public override void Retranslate()
    {
        base.Retranslate();
        foreach (var row in _missing.Concat(_rows))
            row.Retranslate();
    }

    [RelayCommand]
    private void RemoveMissing()
    {
        _items.Selected.ExceptWith(_missing.Select(row => row.Id));
        FindMissing();
        NotifyChanged();
    }

    public override void Reload()
    {
        foreach (var row in _rows)
            row.Refresh();
        FindMissing();
        RefreshIcons();
    }

    public override Task LookAgain(string path) => _icons.LookAgain(path);

    public override async Task LoadAsync(string? path)
    {
        var loading = _icons.LoadAsync(path);
        // A game update changes the file, and with it the list.
        var source = path is null ? ((string, DateTime)?)null : (path, File.GetLastWriteTimeUtc(path));
        if (path != null && source == _source)
        {
            await loading;
            return;
        }

        int version = ++_version;
        _source = source;
        _rows = [];
        _catalog = null;
        FindMissing();
        NotifyChanged();
        WhyEmpty = path == null ? T("Choose the game file to load items.") : T("Reading unique items…");
        await loading;
        if (path == null || version != _version)
            return;
        try
        {
            var catalog = await Task.Run(() => _items.ReadCatalog(path));
            if (version != _version)
                return;
            _catalog = catalog;
            _rows = catalog.Items.Select(c => Row(c, c.Partial ? " " + T("(some variants)") : Phrase.Empty)).ToArray();
            FindMissing();
            NotifyChanged();
            WhyEmpty = null;
        }
        catch (Exception e)
        {
            if (version != _version)
                return;
            _source = null;
            WhyEmpty = T($"Cannot read unique items: {Of(e)}");
        }
    }
}

public sealed class UniqueRow(UniqueChoice choice, Phrase note, UniqueItems patch, IconCatalog icons,
    Action selectionChanged, Action iconChanged) : ObservableObject, IIconRow
{
    public string Id => choice.Name;
    public string Name => choice.Name + note;
    internal void Retranslate()
    {
        OnPropertyChanged("");
        _icon?.Retranslate();
    }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(IsOn));
        RefreshIcon();
    }

    internal void RefreshIcon() => _icon?.Refresh();

    private IconPickerViewModel? _icon;
    public IconPickerViewModel Icon => _icon ??= new IconPickerViewModel(
        icons, T($"Icon for {choice.Name}"), () => patch.IconOf(choice.Name),
        icon => { patch.SetIcon(choice.Name, icon); iconChanged(); },
        () => patch.OwnIcons.ContainsKey(choice.Name),
        () => { patch.RemoveOwnIcon(choice.Name); iconChanged(); });

    public bool IsOn
    {
        get => patch.Selected.Contains(choice.Name);
        set
        {
            if (value == IsOn)
                return;
            if (value) patch.Selected.Add(choice.Name);
            else patch.Selected.Remove(choice.Name);
            OnPropertyChanged();
            selectionChanged();
        }
    }
}
