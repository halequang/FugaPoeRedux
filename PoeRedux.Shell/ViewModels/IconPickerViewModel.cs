using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Data;
using PoeRedux.Models;
using System.Runtime.InteropServices;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

public interface IIconRow
{
    string Name { get; }
    IconPickerViewModel? Icon { get; }
    bool IsOn { get; set; }
    /// <summary>What the last Apply could not do for this row, or null.</summary>
    string? Note => null;
}

/// <summary>One minimap icon of the game, with its picture from the game's icon sheet.</summary>
public sealed record IconViewModel(string Name, Bitmap? Picture, bool IsEmpty, bool IsSelected = false)
{
    public bool HasPicture => Picture is not null;
}

/// <summary>The picker edits a single icon, independently of how the patch stores it.</summary>
public sealed partial class IconPickerViewModel : ObservableObject
{
    private readonly IconCatalog _catalog;
    private readonly Func<string> _read;
    private readonly Action<string> _write;
    private readonly Phrase _title;
    private readonly Func<bool>? _isOwn;
    private readonly Action? _follow;

    /// <param name="isOwn">For an icon that can follow a shared one: whether it is set by itself now.</param>
    /// <param name="follow">Makes it follow the shared one again.</param>
    public IconPickerViewModel(IconCatalog catalog, Phrase title, Func<string> read, Action<string> write,
        Func<bool>? isOwn = null, Action? follow = null)
    {
        _isOwn = isOwn;
        _follow = follow;
        _catalog = catalog;
        _read = read;
        _write = write;
        _title = title;
    }

    public string Title => _title;
    public string Name => _read();
    public string InUseText => T($"In use: {InUse}");
    public Bitmap? Picture => _catalog.Find(Name)?.Picture;
    public bool HasPicture => Picture is not null;

    /// <summary>Whether the button shows the name: not while the pictures are read, which would make it jump (OO-4).</summary>
    public bool ShowsName => !HasPicture && !_catalog.IsReading;

    /// <summary>The icon in use, and whether an update took it out of the game. It stays chosen until the user picks another.</summary>
    public string InUse => _catalog.IsGone(Name) ? T($"{Name} (no longer in the game)") : Name;

    /// <summary>Whether it can be made to follow the shared icon again.</summary>
    public bool CanFollow => _isOwn?.Invoke() == true;

    /// <summary>Loading, a missing game file or a read error, as the picker shows it.</summary>
    public string? Note => _catalog.IconsNote;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Matches), nameof(HasNoMatches))]
    public partial string Search { get; set; } = "";

    private IEnumerable<IconViewModel> FilteredIcons(string name)
    {
        var search = Search.Trim();
        return _catalog.Icons.Where(i => (!i.IsEmpty || i.Name == name)
            && i.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    // Only the selected cell differs from the shared catalog.
    public IReadOnlyList<IconViewModel> Matches
    {
        get
        {
            var name = Name;
            return FilteredIcons(name).Select(i => i.Name == name ? i with { IsSelected = true } : i).ToList();
        }
    }

    public bool HasNoMatches => _catalog.Icons.Count > 0 && !FilteredIcons(Name).Any();

    [RelayCommand]
    private void Pick(IconViewModel cell)
    {
        _write(cell.Name);
        Refresh();
    }

    public void Retranslate() => OnPropertyChanged("");

    [RelayCommand]
    private void Follow()
    {
        _follow?.Invoke();
        Refresh();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(CanFollow));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(InUse));
        OnPropertyChanged(nameof(InUseText));
        OnPropertyChanged(nameof(Picture));
        OnPropertyChanged(nameof(HasPicture));
        OnPropertyChanged(nameof(ShowsName));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(Matches));
        OnPropertyChanged(nameof(HasNoMatches));
    }
}

/// <summary>One icon sheet per game session, shared by every picker in that session.</summary>
public sealed class IconCatalog(PoeGame game)
{
    private readonly Dictionary<string, IconViewModel> _byName = new(StringComparer.Ordinal);
    private string? _path;
    private DateTime? _modified;
    private Task _loading = Task.CompletedTask;
    private int _version;

    internal event Action? Changed;
    internal IReadOnlyList<IconViewModel> Icons { get; private set; } = [];
    internal Phrase? IconsNote { get; private set; } = T("Choose the game file to see the icons.");
    internal IconViewModel? Find(string name) => _byName.GetValueOrDefault(name);

    /// <summary>Whether the first pictures of this file are on their way.</summary>
    internal bool IsReading { get; private set; }

    /// <summary>Ends when the list is there and the game file is closed.</summary>
    public Task Reading => _loading;

    /// <summary>Whether the list was read and does not have the icon.</summary>
    internal bool IsGone(string name) => Icons.Count > 0 && !_byName.ContainsKey(name);

    public Task LoadAsync(string? path)
    {
        // A game update changes the file, and with it the list.
        var modified = path is null ? (DateTime?)null : File.GetLastWriteTimeUtc(path);
        if (path != null && path == _path && modified == _modified)
            return _loading;
        var sameFile = path == _path;
        (_path, _modified) = (path, modified);
        return _loading = ReadAsync(path, sameFile, ++_version);
    }

    /// <summary>Reads the icons again if they are from <paramref name="path"/> and the file changed since.</summary>
    public Task LookAgain(string path) => path == _path ? LoadAsync(path) : Task.CompletedTask;

    private async Task ReadAsync(string? path, bool sameFile, int version)
    {
        // The icons of the same game stay until the new ones are there, so that an open picker can still be used.
        if (!sameFile || Icons.Count == 0)
        {
            Icons = [];
            _byName.Clear();
            IsReading = path != null;
            IconsNote = path == null ? T("Choose the game file to see the icons.") : T("Reading icons from the game file…");
            Changed?.Invoke();
        }
        if (path == null)
            return;

        try
        {
            // The pictures are turned into bitmaps off the window's thread too: there are hundreds of them.
            var (pictures, problem) = await MinimapIconPictures.ReadAsync(path, game);
            var icons = await Task.Run(() =>
                pictures.Select(p => new IconViewModel(p.Name, ToBitmap(p.Rgba), p.Rgba is { } px && IsTransparent(px))).ToList());
            if (version != _version)
            {
                foreach (var icon in icons)
                    icon.Picture?.Dispose();
                return;
            }
            IsReading = false;
            Icons = icons;
            _byName.Clear();
            foreach (var icon in icons)
                _byName.TryAdd(icon.Name, icon);
            IconsNote = problem is null ? null : T($"Could not read the icon pictures, so the list shows names: {problem}");
        }
        catch (Exception e)
        {
            if (version != _version)
                return;
            IsReading = false;
            _modified = null; // the next look tries again
            IconsNote = T($"Could not read the icons: {Of(e)}");
        }
        Changed?.Invoke();
    }

    private static bool IsTransparent(byte[] rgba)
    {
        for (var i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] != 0)
                return false;
        }
        return true;
    }

    private static Bitmap? ToBitmap(byte[]? rgba)
    {
        if (rgba is null)
            return null;
        const int size = MinimapIconSheet.CellSize;
        var bitmap = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using var buffer = bitmap.Lock();
        for (var row = 0; row < size; row++)
            Marshal.Copy(rgba, row * size * 4, buffer.Address + row * buffer.RowBytes, size * 4);
        return bitmap;
    }
}
