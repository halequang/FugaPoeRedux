namespace PoeRedux.Services;

/// <summary>What a look at every original in the backup found. The BC rules are in docs/product/requirements.md.</summary>
/// <param name="Good">Originals with the bytes that were backed up.</param>
/// <param name="Missing">Files whose original is not in the backup folder.</param>
/// <param name="Damaged">Files whose original has other bytes, or cannot be unpacked.</param>
/// <param name="Unknown">Files whose original can be read, but that nothing can be compared with (BC-6).</param>
public sealed record BackupCheck(int Good, IReadOnlyList<string> Missing, IReadOnlyList<string> Damaged, IReadOnlyList<string> Unknown)
{
    public int Total => Good + Missing.Count + Damaged.Count + Unknown.Count;

    /// <summary>
    /// Reads the original of every patched file and compares it with its hash (BC-4). It only reads. Not while a run uses
    /// <paramref name="store"/>.
    /// </summary>
    /// <param name="progress">Gets the number of originals done, and of all.</param>
    /// <exception cref="IOException">An archive cannot be opened now, as when another program holds it: it may be whole (BC-7).</exception>
    /// <exception cref="OperationCanceledException">It was stopped.</exception>
    public static BackupCheck Run(BackupStore store, IProgress<(int Done, int Total)>? progress = null, CancellationToken stop = default)
    {
        const int step = 256;
        // By archive, so that each is read from its start.
        var files = store.Entries.Where(e => e.Value.IsPatched && !e.Value.Created)
            .OrderBy(e => e.Value.Archive, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();
        var good = 0;
        List<string> missing = [], damaged = [], unknown = [];
        try
        {
            for (var i = 0; i < files.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                if (i % step == 0)
                    progress?.Report((i, files.Count));
                var (path, entry) = files[i];
                if (entry.Lost || store.IsOutOfReach(entry))
                {
                    missing.Add(path);
                    continue;
                }
                try
                {
                    store.ReadOriginal(path);
                    // The hash of a rebuilt entry was made from the archive itself, so it proves nothing.
                    if (entry.Legacy || entry.Rebuilt)
                        unknown.Add(path);
                    else
                        good++;
                }
                catch (DamagedOriginalException) { damaged.Add(path); }
                catch (FileNotFoundException) { missing.Add(path); } // gone since the list was read
            }
        }
        finally { store.ForgetReads(); }
        return new BackupCheck(good, missing, damaged, unknown);
    }
}
