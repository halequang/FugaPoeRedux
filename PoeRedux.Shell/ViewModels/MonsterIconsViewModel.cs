using CommunityToolkit.Mvvm.ComponentModel;
using PoeRedux.Patches;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>A heading of Monster Icons and the switches under it.</summary>
public sealed partial class IconSectionViewModel(string title, IReadOnlyList<SwitchItemViewModel> switches) : ObservableObject
{
    public string Title => Known(title).Edit(text => text.ToUpperInvariant());
    public IReadOnlyList<SwitchItemViewModel> Switches { get; } = switches;

    /// <summary>How many of the heading's switches are on.</summary>
    public string Count => $"{Switches.Count(s => s.IsOn)}/{Switches.Count}";

    public void Refresh() => OnPropertyChanged(nameof(Count));
    public void Retranslate() => OnPropertyChanged("");
}

public sealed class MonsterIconsViewModel : SettingsViewModel
{
    private readonly IconCatalog _icons;

    public MonsterIconsViewModel(MonsterIcons patch, IconCatalog icons) : base(patch)
    {
        _icons = icons;
        _icons.Changed += RefreshIcons;
        Switches = patch.Switches.Select(s => new SwitchItemViewModel(s, patch, SwitchChanged)
        {
            Icon = patch.IconOf(s.Id) is null ? null : new IconPickerViewModel(icons, T($"Icon for {Known(s.Name).Edit(name => name.ToLowerInvariant())}"),
                () => patch.IconOf(s.Id) ?? "", icon => { patch.SetIcon(s.Id, icon); NotifyChanged(); }),
        }).ToList();
        Sections = Switches
            .GroupBy(s => patch.SectionOf(s.Id))
            .OrderBy(g => g.Key == MonsterIcons.BeastsSection)
            .Select(g => new IconSectionViewModel(g.Key, g.ToList()))
            .ToList();
    }

    public IReadOnlyList<SwitchItemViewModel> Switches { get; }

    /// <summary>The switches under their headings: monsters first and open, then each kind of object.</summary>
    public IReadOnlyList<IconSectionViewModel> Sections { get; }

    private void SwitchChanged()
    {
        foreach (var section in Sections)
            section.Refresh();
        NotifyChanged();
    }

    public override string Summary => T($"{Switches.Count(s => s.IsOn)} of {Switches.Count}");

    public override void Retranslate()
    {
        base.Retranslate();
        foreach (var item in Switches)
            item.Retranslate();
        foreach (var section in Sections)
            section.Retranslate();
    }

    public override bool ReadsList => true;
    public override Task Reading => _icons.Reading;
    public override Task LoadAsync(string? path) => _icons.LoadAsync(path);
    public override Task LookAgain(string path) => _icons.LookAgain(path);

    public override void ShowParts() => Reload();

    private void RefreshIcons()
    {
        foreach (var item in Switches)
            item.Icon?.Refresh();
    }

    public override void Reload()
    {
        foreach (var item in Switches)
            item.Refresh();
        foreach (var section in Sections)
            section.Refresh();
    }
}
