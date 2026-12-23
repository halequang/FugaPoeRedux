using PoeRedux.Patches;

namespace PoeRedux.Services;

/// <summary>A folder of the game that holds files a patch changes.</summary>
/// <param name="Path">Full path, lowercase and '/'-separated.</param>
/// <param name="Files">Files of the patch in the folder and below it.</param>
/// <param name="MoreFiles">Files that keeping the folder also keeps, because a kept path covers longer names: a/boss keeps a/boss_room.</param>
/// <param name="More">The names next to the folder that hold them.</param>
public sealed record GameFolder(string Path, int Files, int MoreFiles, IReadOnlyList<string> More);

/// <param name="Folders">Every folder with files of the patch, the shortest path first.</param>
/// <param name="Missing">The entries of the built-in lists that match no file of the patch in this game (LF-1).</param>
public sealed record PatchFolders(IReadOnlyList<GameFolder> Folders, IReadOnlySet<string> Missing);

/// <summary>The folders to choose from in a <see cref="FolderSweepPatch"/>. The FS rules are in docs/product/requirements.md.</summary>
public static class GameFolders
{
    /// <summary>How many folders a search shows (FS-6).</summary>
    public const int MaxShown = 100;

    /// <summary>
    /// The folders of each patch, by its id. Only the index is read, and it is opened for reading and shared, so the game
    /// may be running. The paths of the whole game are in memory meanwhile, so all patches are answered at once.
    /// </summary>
    public static IReadOnlyDictionary<string, PatchFolders> Read(string path, IReadOnlyList<FolderSweepPatch> patches) =>
        GameIndex.ReadOnly(path, index =>
        {
            index.ParsePaths();
            var files = index.Files.Values.Select(f => f.Path).OfType<string>()
                // Added by PoE Redux itself, and gone after a Restore.
                .Where(p => !p.StartsWith(PatchPlan.ObjectPrefix, StringComparison.Ordinal) && patches.Any(patch => patch.CanChange(p)))
                .Order(StringComparer.Ordinal).ToArray();
            return patches.ToDictionary(p => p.Id, p => FoldersOf(p, files), StringComparer.Ordinal);
        });

    private static PatchFolders FoldersOf(FolderSweepPatch patch, string[] sorted)
    {
        var files = Array.FindAll(sorted, patch.CanChange);
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            // Up to the folder of the patch, or to one that another file already brought.
            for (var end = file.LastIndexOf('/'); end > patch.Root.Length && folders.Add(file[..end]); end = file.LastIndexOf('/', end - 1)) { }
        }
        return new PatchFolders(
            folders.Select(f => Count(f, files)).OrderBy(f => f.Path.Length).ThenBy(f => f.Path, StringComparer.Ordinal).ToArray(),
            patch.DefaultKept.Concat(patch.SafeKept).Where(k => StartingWith(k, files) is var (start, end) && start == end).ToHashSet(StringComparer.Ordinal));
    }

    private static GameFolder Count(string folder, string[] files)
    {
        // As the patch matches kept folders: by the start of the path. In sorted paths, those with the same start are neighbors.
        var all = StartingWith(folder, files);
        var own = StartingWith(folder + "/", files);
        var more = new List<string>();
        var name = folder.LastIndexOf('/') + 1;
        for (var i = all.Start; i < all.End; i++)
        {
            if (i == own.Start)
                i = own.End;
            if (i >= all.End)
                break;
            var end = files[i].IndexOf('/', folder.Length);
            var next = end < 0 ? files[i][name..] : files[i][name..end];
            if (!more.Contains(next))
                more.Add(next);
        }
        return new GameFolder(folder, own.End - own.Start, all.End - all.Start - (own.End - own.Start), more);
    }

    private static (int Start, int End) StartingWith(string start, string[] files)
    {
        var first = FirstIndex(0, i => string.CompareOrdinal(files[i], start) >= 0);
        return (first, FirstIndex(first, i => !files[i].StartsWith(start, StringComparison.Ordinal)));

        int FirstIndex(int low, Func<int, bool> reached)
        {
            var high = files.Length;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (reached(middle)) high = middle;
                else low = middle + 1;
            }
            return low;
        }
    }

    /// <summary>The folders whose path or plain name has every word of <paramref name="text"/>, the shortest path first (FS-1, FS-6, FN-5).</summary>
    public static IReadOnlyList<GameFolder> Find(IReadOnlyList<GameFolder> folders, string text)
    {
        var words = text.ToLowerInvariant().Replace('\\', '/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? [] : folders.Where(f =>
        {
            // The English name counts in Vietnamese too: guides and other players use it.
            var name = FolderNames.For(f.Path).Name is { } known ? known + "\n" + Phrase.Known(known) : "";
            return Array.TrueForAll(words, w => f.Path.Contains(w, StringComparison.Ordinal) || name.Contains(w, StringComparison.OrdinalIgnoreCase));
        }).ToArray();
    }
}
