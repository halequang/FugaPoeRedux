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
        // Every other change ends the undo of a paste, and with it what was said about it.
        Changed += (_, _) => { if (!_pasting) ListSaid = null; RefreshList(); };
        ListRead += (_, _) => RefreshList();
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

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CatalogNote)), NotifyPropertyChangedFor(nameof(PasteTip)), NotifyPropertyChangedFor(nameof(CopyTip))]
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
        return Switch(Choices.Where(row => row.IsOn != on).Select(row => row.Id).ToList(), on);
    }

    private Action Switch(IReadOnlyList<string> changed, bool on)
    {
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

    // A list of names from and for other people. The UL rules are in docs/product/window-additions.md.

    private bool _pasting;

    /// <summary>What the last "Paste list" or "Copy list" did, or null.</summary>
    public string? ListNote => ListSaid;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ListNote))]
    private partial Phrase? ListSaid { get; set; }

    public bool CanPaste => _catalog is not null;
    public bool CanCopy => CanPaste && _items.Selected.Count > 0;
    public string PasteTip => WhyEmpty ?? T("Turns on the uniques that are named in the clipboard");
    public string CopyTip => WhyEmpty ?? (CanCopy ? T("Copies the names of the uniques that are on") : T("Turn on a unique first."));

    /// <summary>The names that are on, one on each line (UL-5).</summary>
    public string NamesToCopy => string.Join(Environment.NewLine, _items.Selected.Order(StringComparer.OrdinalIgnoreCase));

    /// <summary>Turns on the uniques named in a text. Those that are on stay on (UL-3), and Undo takes it back (UL-4).</summary>
    public void Paste(string? text)
    {
        if (!CanPaste)
            return;
        if (string.IsNullOrWhiteSpace(text) || NameList.IsTooLong(text))
        {
            ListSaid = string.IsNullOrWhiteSpace(text) ? T("There is no text in the clipboard.") : T("The text in the clipboard is too long for a list of names.");
            return;
        }
        // A selected unique that the game no longer has is still a known name.
        var list = NameList.Read(text, _catalog!.Items.Select(i => i.Name).Concat(_items.Selected));
        var off = list.Found.Where(name => !_items.Selected.Contains(name)).ToList();
        if (off.Count > 0)
        {
            _pasting = true;
            try { Bulk(() => Switch(off, true)); }
            finally { _pasting = false; }
        }
        List<Phrase> said = [T($"{off.Count:N0} turned on")];
        if (list.Found.Count > off.Count)
            said.Add(T($"{list.Found.Count - off.Count:N0} on already"));
        if (list.Unknown.Count > 0)
            said.Add(T($"{list.Unknown.Count:N0} not found: {Named(list.Unknown)}"));
        ListSaid = Join(", ", said);
    }

    // The first ones, short enough for the panel: the text can be anything.
    private static Phrase Named(IReadOnlyList<string> unknown)
    {
        const int most = 5, longest = 40;
        var names = string.Join(", ", unknown.Take(most).Select(n => n.Length > longest ? n[..longest] + "…" : n));
        return unknown.Count > most ? T($"{names} and {unknown.Count - most} more") : Raw(names);
    }

    /// <summary>Says how a copy went.</summary>
    public void Copied(bool worked) => ListSaid = !worked ? T("The clipboard is in use by another program. Try again.")
        : _items.Selected.Count == 1 ? T("1 name copied") : T($"{_items.Selected.Count:N0} names copied");

    /// <summary>Says that the clipboard could not be read.</summary>
    public void PasteFailed() => ListSaid = T("The clipboard is in use by another program. Try again.");

    /// <summary>Shows a list without a game file, for the drawn window and the tests.</summary>
    public void ShowItems(IEnumerable<string> names)
    {
        _version++;
        ShowCatalog(new UniqueCatalog([.. names.Select((n, i) => new UniqueChoice(n, [i], false))], new HashSet<string>(), []));
    }

    private void RefreshList()
    {
        foreach (var name in (string[])[nameof(CanPaste), nameof(CanCopy), nameof(PasteTip), nameof(CopyTip)])
            OnPropertyChanged(name);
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

    private void ShowCatalog(UniqueCatalog catalog)
    {
        _catalog = catalog;
        _rows = catalog.Items.Select(c => Row(c, c.Partial ? " " + T("(some variants)") : Phrase.Empty)).ToArray();
        FindMissing();
        WhyEmpty = null;
        NotifyListRead();
    }

    public override bool ReadsList => true;

    private Task _reading = Task.CompletedTask;
    public override Task Reading => Task.WhenAll(_reading, _icons.Reading);

    public override Task LoadAsync(string? path)
    {
        var loading = _icons.LoadAsync(path);
        // A game update changes the file, and with it the list.
        var source = path is null ? ((string, DateTime)?)null : (path, GameLists.TimeOf(path));
        if (path != null && source == _source)
            return Task.WhenAll(_reading, loading);

        // The items of the same game stay until the new ones are there (OO-5).
        var keep = path != null && path == _source?.Path && _catalog != null;
        _source = source;
        _reading = ReadAsync(path, keep, ++_version);
        return Task.WhenAll(_reading, loading);
    }

    private void Clear()
    {
        _rows = [];
        _catalog = null;
        FindMissing();
        ListSaid = null;
        ShowGone(); // the undo of a bulk change goes with the items
        NotifyListRead();
    }

    private async Task ReadAsync(string? path, bool keep, int version)
    {
        if (!keep)
        {
            Clear();
            WhyEmpty = path == null ? T("Choose the game file to load items.") : T("Reading unique items…");
        }
        if (path == null)
            return;
        try
        {
            var catalog = await _items.ReadCatalogAsync(path);
            if (version != _version)
                return;
            ShowCatalog(catalog);
        }
        catch (Exception e)
        {
            if (version != _version)
                return;
            _source = null;
            if (keep)
                Clear();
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
