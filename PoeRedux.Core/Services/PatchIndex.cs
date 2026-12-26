using LibBundle3;
using LibBundle3.Records;
using System.Runtime.CompilerServices;

namespace PoeRedux.Services;

internal sealed class PatchIndex : LibBundle3.Index
{
    private const string Prefix = "Folders/PoeRedux_";
    private const string Suffix = ".bundle.bin";

    /// <summary>Where the bundles are that a run replaces, beside _.index.bin, and what their names look like.</summary>
    internal const string BundleFolder = "Folders", BundlePattern = "PoeRedux_*" + Suffix;

    // Versions before 1.2.3 wrote to LibBundle3's own bundles.
    private const string OldPrefix = "LibGGPK3/";
    private readonly Func<string, bool> _exists;
    private readonly PatchArchive? _archive;
    private readonly string? _path;
    private readonly Queue<BundleRecord> _reusable = new();
    private readonly List<string> _staged = [];
    private readonly List<string> _retired = [];
    private int _nextBundle;

    public PatchIndex(string path)
        : base(new SwapStream(path), false, false, new FlushedBundleFactory(Path.GetDirectoryName(Path.GetFullPath(path))!))
    {
        _path = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        _exists = file => Path.Exists(Path.Combine(directory, file));
        SelectWritableBundles();
    }

    public PatchIndex(Stream stream, IBundleFactory factory, PatchArchive archive)
        : base(stream, true, false, factory)
    {
        _archive = archive;
        _exists = file => archive.Root.TryFindNode("Bundles2/" + file, out _);
        SelectWritableBundles();
    }

    private void SelectWritableBundles()
    {
        _nextBundle = 0;
        // LibBundle3 normally registers only LibGGPK3/* as writable when reopening.
        // Never append to the game's bundles or another tool's custom bundles.
        var writable = CustomBundles(this);
        writable.Clear();
        foreach (var bundle in Bundles.Span)
            if (IsOurs(bundle.Path) && _exists(bundle.Path) && bundle.Files.Count > 0)
                writable.Add(bundle);
    }

    // FileRecord.Write appends after the last live offset. Rebuild touched bundles instead,
    // keeping their old files on disk until the new index has been flushed.
    public void PrepareWrites(IEnumerable<FileRecord> changes, CancellationToken stop = default)
    {
        var replacing = changes.ToHashSet();
        var writable = CustomBundles(this);
        var touched = replacing.Select(f => f.BundleRecord).ToHashSet();
        touched.IntersectWith(writable);
        // Empty slots between live bundles cannot be removed without renumbering unrelated records.
        foreach (var old in _Bundles)
            if (touched.Contains(old) || (old.Files.Count == 0 && IsOurs(old.Path) && _exists(old.Path)))
                _reusable.Enqueue(old);
        // Also when no bundle is touched: the game uses these until the new index is in place, and the library would write
        // the new files into one of them (WI-2).
        writable.Clear();
        foreach (var old in touched.OrderBy(b => b.BundleIndex))
        {
            // Write redirects the record, mutating old.Files. Snapshot only the survivors.
            var keep = old.Files.Where(f => !replacing.Contains(f)).OrderBy(f => f.Offset).ToArray();
            if (keep.Length == 0)
                continue;
            using var source = bundleFactory.GetBundle(old);
            // One read per file would decompress a whole chunk for each of them.
            PatchRunner.ReadRanges(source, keep, (i, content) =>
            {
                stop.ThrowIfCancellationRequested();
                keep[i].Write(content);
            });
        }
    }

    public override void Save(Oodle.Compressor compressor = Oodle.Compressor.Mermaid,
        Oodle.CompressionLevel compressionLevel = Oodle.CompressionLevel.Normal)
    {
        // A smaller result can leave empty slots. Only trim the tail: other records have fixed indices.
        var count = _Bundles.Length;
        // Slots are queued in index order and reused from the front.
        var unused = _reusable.ToArray();
        for (var i = unused.Length - 1; i >= 0 && unused[i].BundleIndex == count - 1; i--)
            _retired.Add(_Bundles[--count].Path);
        Array.Resize(ref _Bundles, count);
        _reusable.Clear();
        // The new index takes the place of the old one in one step, at its last flush. Before that the game does not know
        // the new bundles, and after it no longer the retired ones (WI-2).
        base.Save(compressor, compressionLevel);
        if (_archive is null)
            _staged.Clear();
        foreach (var path in _retired)
            DeleteBundle(path);
        _retired.Clear();
        // An archive has no such step for one file: everything above waits in memory for this.
        _staged.Clear();
        _archive?.Commit();
        SelectWritableBundles();
    }

    public override void Dispose()
    {
        base.Dispose();
        // An interrupted write before Save leaves the original index and bundles intact.
        foreach (var path in _staged)
            DeleteBundle(path);
        _staged.Clear();
    }

    // Nothing points to it. An error here would tell the player that a run failed that did not, or hide the real one (WI-8).
    private void DeleteBundle(string path)
    {
        try { bundleFactory.DeleteBundle(path); }
        catch (Exception e) when (_archive is null && e is (IOException or UnauthorizedAccessException)) { } // the next run tries again (WI-7)
    }

    /// <summary>Deletes what a run that did not finish left beside the index (WI-7). An archive drops it by itself.</summary>
    public void DeleteLeftovers()
    {
        if (_path is null)
            return;
        SwapStream.DeleteLeftover(_path);
        var root = Path.GetDirectoryName(_path)!;
        var folder = Path.Combine(root, "Folders");
        if (!Directory.Exists(folder))
            return;
        var used = _Bundles.Select(b => b.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(folder, "PoeRedux_*" + Suffix).Select(f => "Folders/" + Path.GetFileName(f)))
        {
            if (IsOurs(file) && !used.Contains(file))
                DeleteBundle(file);
        }
    }

    /// <summary>Room for the second index while both are there: in the game's folder, or for an archive in the backup's.</summary>
    internal (long Game, long Backup) IndexRoom => _archive is null ? (baseBundle.UncompressedSize, 0) : (baseBundle.UncompressedSize, baseBundle.UncompressedSize);

    private static bool IsOurs(string path) =>
        path.StartsWith(Prefix, StringComparison.Ordinal) &&
        path.EndsWith(Suffix, StringComparison.Ordinal) &&
        path.Length > Prefix.Length + Suffix.Length &&
        !path.AsSpan(Prefix.Length, path.Length - Prefix.Length - Suffix.Length).ContainsAnyExceptInRange('0', '9');

    protected override Bundle CreateBundle(string path)
    {
        while (true)
        {
            var name = Prefix + _nextBundle++;
            var file = name + Suffix;
            if (_exists(file) || Array.Exists(_Bundles, b => b.Path == file))
                continue;
            if (!_reusable.TryDequeue(out var old))
            {
                var added = base.CreateBundle(name);
                _staged.Add(file);
                return added;
            }

            var record = new Replacement(name, this, old.BundleIndex);
            var bundle = new WritableBundle(bundleFactory.CreateBundle(file), record);
            _staged.Add(file);
            _Bundles[old.BundleIndex] = record;
            _retired.Add(old.Path);
            return bundle;
        }
    }

    private sealed class Replacement(string name, PatchIndex index, int slot) : BundleRecord(name, 0, index, slot);
    private sealed class AddedFile : FileRecord
    {
        public AddedFile(ulong hash, BundleRecord initial, string path) : base(hash, initial, 0, 0) => Path = path;
    }

    // The client looks up resources by path hash. Keep the game's compressed directory list intact.
    internal void WriteObject(string path, byte[] content)
    {
        var hash = NameHash(path);
        var file = new AddedFile(hash, new Replacement("PoeRedux", this, -1), path);
        _Files.Add(hash, file);
        file.Write(content);
    }

    internal static bool IsReduxFile(FileRecord record) => IsOurs(record.BundleRecord.Path);

    /// <summary>Whether the file comes from a bundle this or an older version of PoE Redux writes to.</summary>
    internal static bool IsPatchedFile(FileRecord record) =>
        IsPatchBundle(record.BundleRecord.Path);

    internal static bool IsPatchBundle(string path) => IsOurs(path) || path.StartsWith(OldPrefix, StringComparison.Ordinal);

    /// <summary>Whether the game loads any file from a bundle that PoE Redux writes to.</summary>
    internal static bool UsesOurBundles(LibBundle3.Index index)
    {
        foreach (var bundle in index.Bundles.Span)
        {
            if (bundle.Files.Count > 0 && IsPatchedFile(bundle.Files.First()))
                return true;
        }
        return false;
    }

    internal void RemoveObject(FileRecord record)
    {
        if (!IsReduxFile(record) || !_Files.Remove(record.PathHash) || !BundleFiles(record.BundleRecord).Remove(record))
            throw new InvalidDataException("Cannot detach Redux object from its bundle.");
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_Files")]
    private static extern ref List<FileRecord> BundleFiles(BundleRecord bundle);
    private sealed class WritableBundle(Stream stream, BundleRecord record) : Bundle(stream, record);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "CustomBundles")]
    private static extern ref List<BundleRecord> CustomBundles(LibBundle3.Index index);
}
