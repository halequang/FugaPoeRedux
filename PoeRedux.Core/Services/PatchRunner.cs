using LibBundle3;
using LibBundle3.Records;
using PoeRedux.Patches;
using System.Runtime.ExceptionServices;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

public enum PatchStage
{
    Preparing,
    Patching,
    Writing,
    Saving,
}

public readonly record struct PatchProgress(PatchStage Stage, int Done, int Total);

/// <param name="FilesChecked">Files read: the ones the selected patches target and the ones an earlier apply changed.</param>
/// <param name="FilesWritten">Files written to the game: patched, or put back to their original.</param>
/// <param name="FilesRestored">Files an earlier apply changed that now hold their original bytes again.</param>
/// <param name="FilesBackedUp">Originals added to the backup.</param>
/// <param name="FilesReplacedByGame">
/// Files an earlier apply changed that the game has replaced since, for example in an update. Their old
/// originals were dropped; a selected patch changed them again from the new version.
/// </param>
/// <param name="PatchesThatFoundNothing">
/// Selected patches that found nothing to change: no game files to work on, or none of the text they look for in them.
/// Either the other game is selected, or a game update moved, renamed or rewrote the files. A patch with nothing chosen
/// is not among them: it did not look.
/// </param>
/// <param name="FilesDamaged">Files a restore left patched, because their originals in the backup are damaged.</param>
/// <param name="UnknownFiles">
/// Files that a restore found in PoE Redux's bundles with bytes it did not write. The game was damaged, so the backup was kept.
/// </param>
/// <param name="Failed">
/// Selected patches that failed while they planned. Nothing of them is in the game: what they had changed before was restored.
/// They are not among <paramref name="PatchesThatFoundNothing"/>.
/// </param>
/// <param name="Planned">For each selected patch, in their order, how many files it wanted to change or add.</param>
/// <param name="OriginalBytes">Only from <see cref="PatchRunner.Try"/>: the bytes of the originals that would be added to the backup.</param>
public sealed record PatchResult(int FilesChecked, int FilesWritten, int FilesRestored, int FilesBackedUp,
    int FilesReplacedByGame, IReadOnlyList<IPatch> PatchesThatFoundNothing, int FilesDamaged = 0, IReadOnlyList<string>? UnknownFiles = null, IReadOnlyList<FailedPatch>? Failed = null,
    IReadOnlyList<int>? Planned = null, long OriginalBytes = 0);

/// <summary>A patch that was left out of a run, and why.</summary>
public sealed record FailedPatch(IPatch Patch, Exception Error);

/// <summary>
/// Makes the game files match the selected patches in one pass over the index.
/// <list type="bullet">
/// <item>A file a selected patch targets is patched from its original: the backup's copy when PoE Redux
/// changed it before, otherwise the file as it is.</item>
/// <item>A file an earlier apply changed that no selected patch targets gets its original back.</item>
/// <item>A file the game replaced after an earlier apply is never overwritten with the old original.</item>
/// </list>
/// Files are read once, grouped by bundle, with bundles processed in parallel; only files whose bytes change
/// are written, and the index is saved once at the end.
/// </summary>
public static class PatchRunner
{
    // Bundles store data in 256 KB Oodle chunks. A file that starts in the chunk where the previous
    // file ends (or in the next one) joins the same read range, so each chunk is decompressed once.
    // The cap bounds the memory one worker holds at a time.
    private const int ChunkSize = 256 * 1024;
    private const int MaxRangeSize = 8 * 1024 * 1024;
    private const int ProgressStep = 256;

    private enum Outcome
    {
        Unchanged,
        Write,
        Restore,
        ReplacedByGame,
        Damaged,
    }

    private sealed class Work(string path, FileRecord record, PlannedFile? planned)
    {
        /// <summary>The file's path. Record.Path is null when the index was opened without paths.</summary>
        public string Path { get; } = path;
        public FileRecord Record { get; } = record;
        public PlannedFile? Planned { get; } = planned;
        public Outcome Outcome;
        public byte[]? Content;

        /// <summary>Hash of <see cref="Content"/> when it is written as a patched file.</summary>
        public string? WrittenHash;

        /// <summary>Hash of the bytes in the game, when PoE Redux wrote them.</summary>
        public string? HeldHash;

        /// <summary>Bytes to back up: the file is about to change and no valid backup holds its original.</summary>
        public byte[]? NewOriginal;

        /// <summary>Hash of the original written back by a restore.</summary>
        public string? RestoredHash;

        /// <summary>The file holds the original its backup entry knows.</summary>
        public bool HoldsOriginal;

        /// <summary>The backup entry belongs to a version of the file the game has replaced since.</summary>
        public bool Stale;

        /// <summary>The file is in PoE Redux's bundles, with bytes that are neither its original nor a known write.</summary>
        public bool Unknown;
    }

    /// <summary>
    /// Writes every original back, except to files the game replaced since PoE Redux changed them, and deletes
    /// the backup, unless the game turns out to be damaged. Files whose originals are lost or damaged stay patched, and the backup goes on listing them. Files are found by
    /// path hash, so <paramref name="index"/> needs no parsed paths.
    /// </summary>
    /// <param name="preflight">Checks what is in the way before anything is written, or null to skip them.</param>
    /// <param name="stop">As for <see cref="Run"/>.</param>
    public static PatchResult Restore(LibBundle3.Index index, BackupStore store, IProgress<PatchProgress>? progress = null, Preflight? preflight = null,
        CancellationToken stop = default)
    {
        var result = Run(index, [], store, progress, preflight: preflight, stop: stop);
        if (result.UnknownFiles is { Count: > 0 } || store.LostCount > 0)
            store.RecordRestore(); // else the list goes
        if (result.UnknownFiles is { Count: > 0 })
            return result; // something is wrong with the game, so the originals may be needed again
        if (store.LostCount > 0)
            store.DeleteOriginals(keepMissing: true);
        else
            store.Delete();
        return result;
    }

    /// <param name="store">The backup of the install that <paramref name="index"/> belongs to.</param>
    /// <param name="notPatched">The user said that the game is not patched, where the app cannot tell.</param>
    /// <exception cref="WrongGameException">The file is from the other game, or patched as that. Nothing was written.</exception>
    /// <exception cref="LostBackupException">A patched file has no original to start from. Nothing was written.</exception>
    /// <exception cref="PatchedElsewhereException">The originals are in another Windows account. Nothing was written.</exception>
    /// <exception cref="MaybePatchedException">With patches: only the user can know if the game is patched. Nothing was written.</exception>
    /// <exception cref="DamagedGameException">With patches: PoE Redux's bundles hold bytes it did not write. Nothing was written.</exception>
    /// <exception cref="DamagedBackupException">With patches: an original in the backup is damaged. Nothing was written.</exception>
    /// <exception cref="PreflightException">A bundle is missing, or a drive has too little room. Nothing was written.</exception>
    /// <param name="preflight">Checks what is in the way before anything is written, or null to skip them.</param>
    /// <exception cref="OperationCanceledException">The player did not want so large a backup. Nothing was written.</exception>
    /// <param name="stop">Stops the run with an <see cref="OperationCanceledException"/>, as if it had never started. It has no effect any
    /// more once the new originals are in the backup: from there the run goes on to its end (CA-2, CA-3).</param>
    public static PatchResult Run(LibBundle3.Index index, IReadOnlyList<IPatch> patches, BackupStore store, IProgress<PatchProgress>? progress = null,
        bool notPatched = false, Preflight? preflight = null, CancellationToken stop = default) =>
        Run(index, patches, store, progress, notPatched, preflight, stop, trying: false);

    /// <summary>
    /// What <see cref="Run"/> would do with <paramref name="patches"/>, without writing (TF-1). It is the same run up to
    /// the first write, so the numbers are those of the Apply that follows (TF-4), and it throws what that Apply would
    /// throw (TF-5). <see cref="PatchResult.FilesWritten"/> counts the files that would be written, and
    /// <see cref="PatchResult.OriginalBytes"/> the room the new originals need at most (TF-3).
    /// </summary>
    /// <param name="store">From <see cref="BackupStore.OpenToTry"/>: the run changes it in memory.</param>
    /// <param name="preflight">The checks of Apply, made here too (TF-5), or null to skip them.</param>
    public static PatchResult Try(LibBundle3.Index index, IReadOnlyList<IPatch> patches, BackupStore store, IProgress<PatchProgress>? progress = null,
        bool notPatched = false, CancellationToken stop = default, Preflight? preflight = null) =>
        Run(index, patches, store, progress, notPatched, preflight, stop, trying: true);

    private static PatchResult Run(LibBundle3.Index index, IReadOnlyList<IPatch> patches, BackupStore store, IProgress<PatchProgress>? progress,
        bool notPatched, Preflight? preflight, CancellationToken stop, bool trying)
    {
        progress?.Report(new(PatchStage.Preparing, 0, 0));
        stop.ThrowIfCancellationRequested();

        try
        {
            if (patches.Count > 0 && GameIndex.GameOf(index) is { } game && game != store.Game)
                throw new WrongGameException(WrongGameException.TextFor(store.Game, game), game);
            // A list made from the archives learns here what the game holds, before anything is decided.
            store.ResolveRebuilt(index);
            store.CheckOtherGame(index, restoring: patches.Count == 0);
            // Restoring without a backup writes nothing, so there is nothing to ask.
            store.CheckMark(index, confirmed: notPatched || patches.Count == 0);

            var lost = ForgetCleanLost(index, store);
            if (lost > 0 && patches.Count > 0)
                throw new LostBackupException((lost == 1 ? T("1 file is still patched and has no backup.") : T($"{lost:N0} files are still patched and have no backup."))
                    + " " + T("Verify the game files in your launcher, then apply again."));

            // Before the run changes what it is judged by.
            ReplacedBy? replacedBy = patches.Count > 0 && GameIndex.CountReplaced(index, store) > 0 ? store.WhoReplaced(index) : null;

            var plan = new PatchPlan
            {
                ReadOriginal = file =>
                {
                    stop.ThrowIfCancellationRequested();
                    var bytes = file.Read().ToArray();
                    return store.Find(file.Path) is { } entry && entry.Wrote(BackupStore.Hash(bytes))
                        ? store.ReadOriginal(file.Path) : bytes;
                }
            };
            // Restoring alone needs no tree: files are found by path hash, and the index may be opened without paths.
            var root = patches.Count > 0 ? index.BuildTree(true) : null;
            var failed = new List<FailedPatch>();
            try
            {
                for (var i = 0; i < patches.Count; i++)
                {
                    stop.ThrowIfCancellationRequested();
                    plan.Patch = i;
                    try { patches[i].Collect(root!, plan); }
                    catch (Exception e) when (ErrorAdvice.IsOfPatch(e))
                    {
                        // As if it were off: the files that only it changed before are restored below.
                        plan.Drop(i);
                        failed.Add(new FailedPatch(patches[i], e));
                    }
                }
            }
            catch (DamagedOriginalException)
            {
                // Nothing will be patched. Without a plan, every file that is patched now is checked, to count them all.
                plan = new PatchPlan { ReadOriginal = plan.ReadOriginal };
            }
            // Set while the files are patched, for each patch that changed one; transforms work on the originals, so a
            // patch that changes nothing found nothing to change.
            var changed = new bool[patches.Count];

            var work = plan.Files.Select(f => new Work(f.Record.Path, f.Record, f)).ToList();
            var planned = work.Select(w => w.Path).ToHashSet(StringComparer.Ordinal);
            foreach (var (path, entry) in store.Entries)
            {
                if (!entry.Created && !entry.Lost && entry.IsPatched && !planned.Contains(path) && index.TryGetFile(path, out var record))
                    work.Add(new Work(path, record, null));
            }

            preflight?.BundlesExist(work.Select(w => w.Record.BundleRecord.Path));
            ReadAndDecide(work, store, changed, progress, stop);

            var unknown = work.Where(w => w.Unknown).Select(w => w.Path).Order(StringComparer.Ordinal).ToList();
            if (unknown.Count > 0 && patches.Count > 0)
                throw new DamagedGameException(unknown);
            var damaged = work.Where(w => w.Outcome == Outcome.Damaged).ToList();
            if (damaged.Count > 0 && patches.Count > 0)
                throw new DamagedBackupException(damaged.Count);

            var toWrite = work.Where(w => w.Outcome is Outcome.Write or Outcome.Restore).ToList();
            var keepAll = store.LostCount + damaged.Count > 0;
            // Restoring puts back all that can be. Otherwise a file that stays as it is may be patched too.
            var patched = keepAll || plan.Objects.Count > 0 || (patches.Count > 0 && work.Exists(w => w.Outcome == Outcome.Write
                || (w.Outcome == Outcome.Unchanged && !w.HoldsOriginal && store.Find(w.Path) is { IsPatched: true })));
            var mark = MarkToWrite(index, store, patched, writes: toWrite.Count > 0);
            var objects = PrepareObjects(index, store, plan, changed, toWrite, mark, keepAll, stop, write: !trying);
            // Once the run knows what it writes, and before it writes (AP-3). Added objects are small and count with the game's.
            // The new index is written beside the old one.
            var room = toWrite.Count > 0 || objects.Writes > 0 || mark is not null ? (index as PatchIndex)?.IndexRoom ?? default : default;
            var newOriginals = toWrite.Sum(w => (long)(w.NewOriginal?.Length ?? 0));
            preflight?.Room(toWrite.Sum(w => (long)w.Content!.Length) + plan.Objects.Values.Sum(o => (long)o.Content.Length) + room.Game,
                newOriginals + room.Backup);
            // After the checks of Apply, so that what would stop it stops this too (TF-5).
            if (trying)
                return new PatchResult(
                    FilesChecked: work.Count + objects.Checked,
                    FilesWritten: toWrite.Count + objects.Writes,
                    FilesRestored: work.Count(w => w.Outcome == Outcome.Restore) + objects.Removed.Count,
                    FilesBackedUp: work.Count(w => w.NewOriginal is not null),
                    FilesReplacedByGame: work.Count(w => w.Stale),
                    PatchesThatFoundNothing: patches.Where((p, i) => !changed[i] && !p.NothingChosen && !failed.Exists(f => f.Patch == p)).ToList(),
                    FilesDamaged: damaged.Count,
                    UnknownFiles: unknown,
                    Failed: failed,
                    Planned: plan.CountByPatch(patches.Count),
                    OriginalBytes: work.Sum(w => (long)(w.NewOriginal?.Length ?? 0)));
            preflight?.ConfirmBackup(newOriginals);
            using var session = store.BeginSession();
            for (var i = 0; i < toWrite.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                var item = toWrite[i];
                if (item.NewOriginal is { } original)
                    session.Add(item.Path, original);
                item.Record.Write(item.Content!);
                item.Content = null; // the index keeps its own copy until Save
                if ((i + 1) % ProgressStep == 0 || i + 1 == toWrite.Count)
                    progress?.Report(new(PatchStage.Writing, i + 1, toWrite.Count));
            }

            // Order matters if anything fails part way:
            // 1. The new originals are on disk before any game file changes.
            // 2. The backup list knows the new hashes before the index is saved. Each entry keeps the hash of
            //    the write before too, so after a failed save the file is still recognised as PoE Redux's.
            // 3. The index is saved, and the mark with it, then the older hashes are dropped.
            // Until the archive has its name, nothing but new bundles and temporary files was written.
            if (session.Commit(stop))
                store.AddArchive(session.ArchivePath);
            foreach (var item in work)
                // In a damaged game a file that looks replaced may not be, so its original is kept too.
                if (unknown.Count == 0 || !item.Stale)
                    Record(store, item, session.ArchiveName);
            var writes = toWrite.Count > 0 || objects.Writes > 0 || mark is not null;
            try { store.Save(beforeGame: writes); }
            catch when (session.IsCommitted)
            {
                // Nothing names it, and without a list it would pass for a backup from before there were lists.
                store.DropArchive(session.ArchivePath);
                throw;
            }

            if (writes)
            {
                progress?.Report(new(PatchStage.Saving, 0, 0));
                index.Save();
                foreach (var path in objects.Removed)
                    store.Forget(path);
                // Until Save succeeds, a retry still needs to recognize the previous patched bytes.
                foreach (var item in toWrite)
                    if (item.Outcome == Outcome.Restore)
                        store.RecordOriginal(item.Path, item.RestoredHash!);
                store.KeepLatestWrites();
                store.Save();
            }

            // Only now: an Apply that did not finish is not one that the launcher undid (LL-4).
            if (patches.Count > 0)
            {
                store.RecordApply(index, replacedBy);
                store.Save();
                store.SavePatches(work.Where(w => w.Planned is { ChangedBy.Count: > 0 })
                    .Select(w => (w.Path, w.Planned!.ChangedBy.Select(p => patches[p].Id)))
                    .Concat(plan.Objects.Select(o => (o.Key, o.Value.Owners.Order().Select(p => patches[p].Id)))));
            }

            (index as PatchIndex)?.DeleteLeftovers();

            // Only now: after a crash before this, the next restore finds the damage again.
            if (damaged.Count > 0)
            {
                damaged.ForEach(d => store.MarkDamaged(d.Path));
                store.Save();
            }

            return new PatchResult(
                FilesChecked: work.Count + objects.Checked,
                FilesWritten: toWrite.Count + objects.Writes,
                FilesRestored: work.Count(w => w.Outcome == Outcome.Restore) + objects.Removed.Count,
                FilesBackedUp: work.Count(w => w.NewOriginal is not null),
                FilesReplacedByGame: work.Count(w => w.Stale),
                PatchesThatFoundNothing: patches.Where((p, i) => !changed[i] && !p.NothingChosen && !failed.Exists(f => f.Patch == p)).ToList(),
                FilesDamaged: damaged.Count,
                UnknownFiles: unknown,
                Failed: failed,
                Planned: plan.CountByPatch(patches.Count));
        }
        finally
        {
            store.CloseArchives();
        }
    }

    // Forgets the files with a lost original that hold the game's bytes again, and returns how many are still patched.
    private static int ForgetCleanLost(LibBundle3.Index index, BackupStore store)
    {
        store.ForgetReplacedLost(index);
        var files = new List<(string Path, string? Original, FileRecord Record)>();
        foreach (var (path, entry) in store.Entries)
        {
            if (entry.Lost && index.TryGetFile(path, out var record))
                files.Add((path, entry.Original, record));
        }
        // PoE Redux's bundles hold restored originals too. Any other bytes there are a patch, known or not.
        var clean = new bool[files.Count];
        ReadFiles(files.ConvertAll(f => f.Record), (i, bytes) => clean[i] = files[i].Original == BackupStore.Hash(bytes));
        for (var i = 0; i < files.Count; i++)
        {
            if (clean[i])
                store.Forget(files[i].Path);
        }
        return store.LostCount;
    }

    // The mark the game needs after this run, or null when it has it, or has none and needs none.
    private static InstallMark? MarkToWrite(LibBundle3.Index index, BackupStore store, bool patched, bool writes)
    {
        if (index is not PatchIndex)
            return null;
        var current = InstallMark.Read(index);
        if (!patched && !writes && current is null)
            return null;
        var wanted = new InstallMark(patched ? store.EnsureId() : null);
        return wanted == current ? null : wanted;
    }

    private static (int Checked, int Writes, List<string> Removed) PrepareObjects(
        LibBundle3.Index index, BackupStore store, PatchPlan plan, bool[] changed, List<Work> writes, InstallMark? mark, bool keepAll, CancellationToken stop,
        bool write = true)
    {
        var paths = plan.Objects.Keys.Union(store.Entries.Where(p => p.Value.Created).Select(p => p.Key)).ToArray();
        if (index is not PatchIndex target)
        {
            if (paths.Length != 0)
                throw new InvalidOperationException("Creating Redux objects requires PatchIndex.");
            return (0, 0, []);
        }

        var detach = new List<FileRecord>();
        var removed = new List<string>();
        var added = new List<(string Path, byte[] Content)>();
        foreach (var path in paths)
        {
            // A file that stays patched may use the object.
            if (keepAll)
                continue;
            if (!PatchPlan.IsObjectPath(path))
                throw new InvalidDataException("Invalid Redux object path: " + path);
            var entry = store.Find(path);
            var wanted = plan.Objects.TryGetValue(path, out var obj);
            var hash = wanted ? BackupStore.Hash(obj.Content) : null;
            if (wanted)
                foreach (var owner in obj.Owners)
                    changed[owner] = true;
            if (index.TryGetFile(path, out var record))
            {
                // Nobody else adds files here and to these bundles: a list that was made again from the archives lacks it.
                if (entry is null && PatchIndex.IsReduxFile(record))
                    entry = new BackupEntry { Archive = "", Created = true, Written = [BackupStore.Hash(record.Read().Span)] };
                var current = entry is { Created: true } && PatchIndex.IsReduxFile(record)
                    ? BackupStore.Hash(record.Read().Span) : null;
                if (current == null || !entry!.Wrote(current))
                {
                    if (wanted)
                        throw new InvalidDataException("Redux object path already in use: " + path);
                    store.Forget(path);
                    continue;
                }
                store.RecordWrite(path, entry, current); // as in Record
                if (wanted && current == hash)
                    continue;
                detach.Add(record);
                if (!wanted)
                {
                    removed.Add(path);
                    continue;
                }
            }
            else if (!wanted)
            {
                store.Forget(path);
                continue;
            }
            added.Add((path, obj.Content));
            store.RecordWrite(path, entry is { Created: true } ? entry :
                new BackupEntry { Archive = "", Created = true }, hash!);
        }

        var writeCount = added.Count + removed.Count;
        if (mark is not null)
        {
            if (index.TryGetFile(InstallMark.Path, out var old))
                detach.Add(old);
            added.Add((InstallMark.Path, mark.Bytes));
        }

        // A run that only tries counts, and stops here: below, the bundles change.
        if (!write)
            return (paths.Length, writeCount, removed);
        foreach (var record in detach)
            target.RemoveObject(record);
        if (writes.Count != 0 || detach.Count != 0 || added.Count != 0)
            target.PrepareWrites(writes.Select(w => w.Record).Concat(detach), stop);
        foreach (var obj in added)
            target.WriteObject(obj.Path, obj.Content);
        return (paths.Length, writeCount, removed);
    }

    // Updates the backup list for one file after the writes.
    private static void Record(BackupStore store, Work item, string newArchive)
    {
        var path = item.Path;
        if (item.Stale && item.NewOriginal is null)
        {
            store.Forget(path);
            return;
        }
        // What the game holds comes first: after a run that could not save the index that is not the newest of the list, which
        // keeps only two (or one, after the save), and without it these bytes would look like damage.
        if (item.HeldHash is { } held)
            store.RecordWrite(path, store.Find(path)!, held);
        switch (item.Outcome)
        {
            case Outcome.Write:
                var entry = item.NewOriginal is { } original
                    ? new BackupEntry { Archive = newArchive, Original = BackupStore.Hash(original) }
                    : store.Find(path)!;
                store.RecordWrite(path, entry, item.WrittenHash!);
                break;
            case Outcome.Unchanged when item.HoldsOriginal:
                store.RecordOriginal(path, store.Find(path)!.Original!);
                break;
        }
    }

    /// <summary>
    /// Decides what happens to one file, given its current bytes. Runs on worker threads and only changes
    /// <paramref name="item"/>; reading originals from the backup is thread-safe.
    /// </summary>
    private static void Decide(Work item, byte[] current, BackupStore store, bool[] changed)
    {
        var path = item.Path;
        var entry = store.Find(path);
        var currentHash = BackupStore.Hash(current);

        // source: the bytes the selected patches start from. ours: the file holds bytes PoE Redux wrote.
        byte[] source;
        bool ours;
        if (entry is null)
        {
            source = current;
            ours = false;
        }
        else if (entry.Wrote(currentHash))
        {
            item.HeldHash = currentHash; // before the next line, which fails for a damaged original
            source = store.ReadOriginal(path);
            ours = true;
        }
        else if (entry.Legacy && entry.Written.Count == 0)
        {
            // A backup from before hashes were kept: nothing tells PoE Redux's bytes from the game's. As those
            // versions did, a targeted file is patched as it is, and any other file gets its stored original.
            ours = item.Planned is null;
            source = ours ? store.ReadOriginal(path) : current;
        }
        else if (entry.Original == currentHash)
        {
            // Restored before, put back by the launcher, or never changed because an apply stopped before
            // the index was saved. In the last two cases the entry still lists hashes of patched bytes.
            item.HoldsOriginal = true;
            source = current;
            ours = false;
        }
        else if (PatchIndex.IsReduxFile(item.Record))
        {
            // The game never writes to PoE Redux's bundles, so this is not a new version of the file. An apply stops because
            // of it, and a restore puts the original back.
            item.Unknown = true;
            source = store.ReadOriginal(path);
            ours = true;
        }
        else
        {
            // The game replaced the file after PoE Redux wrote it. The stored original is from the old game
            // version and is never written back; the file as it is now is the new original.
            item.Stale = true;
            if (item.Planned is null)
            {
                item.Outcome = Outcome.ReplacedByGame;
                return;
            }
            source = current;
            ours = false;
            entry = null;
        }

        var result = item.Planned?.Apply(source, changed) ?? source;
        if (result.AsSpan().SequenceEqual(current))
        {
            item.Outcome = Outcome.Unchanged;
            return;
        }

        item.Content = result;
        if (ours && ReferenceEquals(result, source))
        {
            // No selected patch changes this file any more: its original goes back.
            item.Outcome = Outcome.Restore;
            item.RestoredHash = BackupStore.Hash(source);
            return;
        }

        item.Outcome = Outcome.Write;
        item.WrittenHash = BackupStore.Hash(result);
        if (entry is null)
            item.NewOriginal = current;
    }

    private static void ReadAndDecide(List<Work> work, BackupStore store, bool[] changed, IProgress<PatchProgress>? progress, CancellationToken stop)
    {
        var done = 0;
        progress?.Report(new(PatchStage.Patching, 0, work.Count));
        ReadFiles(work.Select(w => w.Record).ToList(), (i, current) =>
        {
            stop.ThrowIfCancellationRequested();
            try { Decide(work[i], current, store, changed); }
            catch (DamagedOriginalException) { work[i].Outcome = Outcome.Damaged; }
            var count = Interlocked.Increment(ref done);
            if (count % ProgressStep == 0 || count == work.Count)
                progress?.Report(new(PatchStage.Patching, count, work.Count));
        });
    }

    /// <summary>
    /// Reads the files bundle by bundle on worker threads, decompressing only the chunks that hold them, and passes
    /// each file's index in <paramref name="records"/> and its bytes to <paramref name="handle"/>, which runs on
    /// several threads at once.
    /// </summary>
    internal static void ReadFiles(IReadOnlyList<FileRecord> records, Action<int, byte[]> handle)
    {
        var bundles = Enumerable.Range(0, records.Count).GroupBy(i => records[i].BundleRecord).ToList();
        var openLock = new object();

        void ProcessBundle(IGrouping<BundleRecord, int> group)
        {
            Bundle bundle;
            lock (openLock) // bundle factories, the GGPK one in particular, are not thread-safe
                bundle = OpenBundle(group.Key);

            using (bundle)
            {
                var items = group.OrderBy(i => records[i].Offset).ToArray();
                ReadRanges(bundle, Array.ConvertAll(items, i => records[i]), (k, content) => handle(items[k], content.ToArray()));
            }
        }

        try
        {
            Parallel.ForEach(bundles, new ParallelOptions { MaxDegreeOfParallelism = System.Environment.ProcessorCount }, ProcessBundle);
        }
        catch (AggregateException e)
        {
            // Report the first real error instead of "One or more errors occurred".
            ExceptionDispatchInfo.Throw(e.InnerExceptions[0]);
        }
    }

    internal delegate void ContentHandler(int index, ReadOnlySpan<byte> content);

    /// <summary>
    /// Reads files of one bundle, given in offset order, decompressing each chunk once, and passes each file's index
    /// and bytes to <paramref name="handle"/>. The bytes are valid only during the call, which may write the file it
    /// is given: a record's place is read before its call, and never after.
    /// </summary>
    internal static void ReadRanges(Bundle bundle, FileRecord[] files, ContentHandler handle)
    {
        for (var start = 0; start < files.Length;)
        {
            var rangeStart = files[start].Offset;
            var rangeEnd = rangeStart + files[start].Size;
            var end = start + 1;
            for (; end < files.Length; end++)
            {
                var next = files[end];
                var nextEnd = Math.Max(rangeEnd, next.Offset + next.Size);
                if (next.Offset / ChunkSize > Math.Max(rangeEnd - 1, 0) / ChunkSize + 1 || nextEnd - rangeStart > MaxRangeSize)
                    break;
                rangeEnd = nextEnd;
            }

            var data = bundle.ReadWithoutCache(rangeStart, rangeEnd - rangeStart);
            for (var k = start; k < end; k++)
                handle(k, data.AsSpan(files[k].Offset - rangeStart, files[k].Size));
            start = end;
        }
    }

    private static Bundle OpenBundle(BundleRecord record)
    {
        if (record.TryGetBundle(out var bundle, out var error))
            return bundle;
        if (error is not null)
            ExceptionDispatchInfo.Throw(error);
        throw new FileNotFoundException("Failed to get bundle: " + record.Path);
    }
}
