using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Patches;
using PoeRedux.Services;

namespace PoeRedux.ViewModels;

/// <summary>
/// The folders of the game, for the panels of Effects, Particles and Microtransactions together. They are read when a
/// player first searches or asks what is in the game: that takes seconds, and most never do.
/// </summary>
public sealed class FolderSource(IReadOnlyList<FolderSweepPatch> patches)
{
    private (string Path, DateTime Changed)? _source;
    private IReadOnlyDictionary<string, PatchFolders>? _folders;

    /// <summary>The game file, or null when there is none to read.</summary>
    public string? Path { get; set; }

    /// <summary>The running or last read. It has the game file open, so Apply and Restore wait for it.</summary>
    public Task Reading { get; private set; } = Task.CompletedTask;

    public string? Error { get; private set; }

    /// <summary>Raised when a read ended.</summary>
    public event EventHandler? Read;

    /// <summary>The folders of a patch, or null while they are read or cannot be.</summary>
    public IReadOnlyList<GameFolder>? For(FolderSweepPatch patch)
    {
        if (Path is not { } path)
            return null;
        var source = (path, File.GetLastWriteTimeUtc(path));
        if (source != _source)
        {
            (_source, _folders, Error) = (source, null, null);
            Reading = ReadAsync(Reading, source);
        }
        return _folders?.GetValueOrDefault(patch.Id)?.Folders;
    }

    /// <summary>The built-in folders that the game does not have, or null when it was not read. Does not start a read.</summary>
    public IReadOnlySet<string>? MissingIn(FolderSweepPatch patch) =>
        IsCurrent ? _folders?.GetValueOrDefault(patch.Id)?.Missing : null;

    /// <summary>Whether a read of this game file runs.</summary>
    public bool IsReading => IsCurrent && _folders is null && Error is null;

    private bool IsCurrent => Path is { } path && (path, File.GetLastWriteTimeUtc(path)) == _source;

    // One at a time: each holds the paths of the whole game in memory.
    private async Task ReadAsync(Task previous, (string Path, DateTime) source)
    {
        await previous;
        if (source != _source)
            return;
        try
        {
            var folders = await Task.Run(() => GameFolders.Read(source.Path, patches));
            if (source == _source)
                _folders = folders;
        }
        catch (Exception e)
        {
            if (source == _source)
                Error = e.Message;
        }
        Read?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lets the next search try again after an error.</summary>
    public void Retry()
    {
        if (Error is not null)
            _source = null;
    }
}

/// <summary>One folder that a search found.</summary>
public sealed partial class FoundFolderViewModel(GameFolder folder, FoldersViewModel list) : ObservableObject
{
    public string Folder => folder.Path;

    /// <summary>What players call it, or null.</summary>
    public string? Name { get; } = FolderNames.For(folder.Path).Name;

    // The list the panel shows when the row is made; a change of the choice searches again.
    private readonly bool _hides = list.Patch.HidesOnly;

    /// <summary>What the folder holds, here and in the other patch.</summary>
    public string Count { get; } = Files(folder.Files) + list.CountInOther(folder.Path);

    /// <summary>A kept path also covers longer names (FS-3).</summary>
    public string? More { get; } = folder.More.Count switch
    {
        0 => null,
        1 => $"Also {Verb(list)} {folder.More[0]}, {Files(folder.MoreFiles)}",
        var count => $"Also {Verb(list)} {count} others that start the same, such as {folder.More[0]}, {Files(folder.MoreFiles)}",
    };

    /// <summary>The kept entry that covers this folder, or null (FS-4).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeptText), nameof(CanKeep), nameof(CanStop))]
    public partial string? KeptBy { get; set; }

    public string? KeptText => KeptBy is null ? null : (_hides ? "Hidden" : "Kept") + (KeptBy == Folder ? "" : $" with {KeptBy}");
    public string KeepLabel => _hides ? "Hide" : "Keep";
    public string StopLabel => _hides ? "Stop hiding" : "Stop keeping";
    private static string Verb(FoldersViewModel list) => list.Patch.HidesOnly ? "hides" : "keeps";
    public bool CanKeep => KeptBy is null;
    public bool CanStop => KeptBy == Folder;

    [RelayCommand]
    private void Keep() => list.Keep(Folder);

    [RelayCommand]
    private void Stop() => list.Remove(Folder);

    internal static string Files(int count) => count == 1 ? "1 file" : $"{count:N0} files";
}
