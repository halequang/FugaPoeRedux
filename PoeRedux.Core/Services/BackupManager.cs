using PoeRedux.Models;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PoeRedux.Services;

/// <summary>
/// What PoE Redux knows about one game file it changed.
/// </summary>
public sealed class BackupEntry
{
    // Added by Redux. There is no original file to archive or write back.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Created { get; set; }
    /// <summary>
    /// Archive file name (poe2.zip, poe2.3.zip) that holds the original bytes. Empty when there is none: see
    /// <see cref="Lost"/> and <see cref="Created"/>. Version 1.2.4 skips such an entry.
    /// </summary>
    public required string Archive { get; set; }

    /// <summary>SHA-256 of the original bytes, or null for a backup made before hashes were kept.</summary>
    public string? Original { get; set; }

    /// <summary>
    /// SHA-256 of the bytes PoE Redux wrote last, and of the write before it. Empty when the file holds its
    /// original bytes. A file whose bytes match none of these was replaced by someone else, a game update
    /// above all, and its stored original belongs to the old game version.
    /// </summary>
    public List<string> Written { get; set; } = [];

    /// <summary>True for an entry read from an archive written before hashes were kept.</summary>
    [JsonIgnore]
    public bool Legacy => !Created && Original is null;

    /// <summary>Whether the game file holds bytes PoE Redux wrote, as far as this entry knows.</summary>
    [JsonIgnore]
    public bool IsPatched => Legacy || Written.Count > 0;

    /// <summary>
    /// The original is gone, because the backup was deleted while the file was patched. The entry only remembers that
    /// the file is patched, so that the next apply does not take it for an original.
    /// </summary>
    [JsonIgnore]
    public bool Lost => !Created && Archive.Length == 0;

    public bool Wrote(string hash) => Written.Contains(hash, StringComparer.Ordinal);
}

/// <summary>The game holds patched files whose originals are gone, so nothing can be patched before they are replaced.</summary>
public sealed class LostBackupException(string message) : InvalidOperationException(message);

/// <summary>The game was patched under another path, and the backup belongs to that one. Nothing was written.</summary>
public sealed class OtherPathException(string message) : InvalidOperationException(message);

/// <summary>Originals in the backup are damaged, so nothing was patched. Restore puts the others back.</summary>
public sealed class DamagedBackupException(int files) : InvalidOperationException(
    (files == 1 ? "1 original in the backup is damaged." : $"{files:N0} originals in the backup are damaged.")
    + " Click Restore original, then verify the game files in your launcher.");

/// <summary>
/// The game loads bytes from PoE Redux's own bundles that PoE Redux did not write, as after a power cut, so nothing was patched.
/// </summary>
public sealed class DamagedGameException(IReadOnlyList<string> files) : InvalidOperationException(
    "The game's files are damaged. Verify the game files in your launcher, then apply again.")
{
    public IReadOnlyList<string> Files { get; } = files;
}

/// <summary>The backup does not hold the bytes it should for one file.</summary>
internal sealed class DamagedOriginalException(string path, Exception? inner = null) : Exception("The original of " + path + " is damaged.", inner);

/// <summary>
/// Original bytes of the game files PoE Redux changes, kept per install: archives poe1.zip, poe1.2.zip, ... with
/// the bytes, and poe1.backup.json with the install's game file and one <see cref="BackupEntry"/> per file. The first
/// install of a game has them in <see cref="BackupDirectory"/>, where older versions keep their only backup, and
/// each further one in a folder there: poe1-2, poe1-3. An apply that changes files without a backup writes one new archive. When the game replaces a
/// file, the next apply backs up the new original in a new archive and the entry points there.
/// </summary>
public sealed class BackupStore
{
    private const int ManifestVersion = 1;
    private const int KeptWrites = 2;

    public static string BackupDirectory { get; set; } = Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
        "PoeRedux", "Backups");

    private readonly string _folder;
    private readonly string _prefix;
    private readonly Dictionary<string, BackupEntry> _entries;
    private readonly Dictionary<string, ZipArchive> _openArchives = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _readLock = new();

    // By file name. Archives that cannot be opened, so that each is tried once, and those that held a damaged original.
    private readonly Dictionary<string, Exception> _unreadable = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _damaged = new(StringComparer.OrdinalIgnoreCase);

    private BackupStore(PoeGame game, string folder, string? install, Dictionary<string, BackupEntry> entries, List<string> archives)
    {
        Game = game;
        _folder = folder;
        Install = install;
        _prefix = Prefix(game);
        _entries = entries;
        Archives = archives;
    }

    public PoeGame Game { get; }

    /// <summary>The game file this backup belongs to, or null for a backup from a version that did not record it.</summary>
    public string? Install { get; private set; }

    /// <summary>
    /// The number that the game's <see cref="InstallMark"/> names this backup by, or null when it never wrote one. It is
    /// random, so that two accounts never use the same.
    /// </summary>
    internal string? Id { get; private set; }

    internal string EnsureId() => Id ??= Guid.NewGuid().ToString("N");

    /// <summary>Archive paths, oldest first.</summary>
    public List<string> Archives { get; }

    public IReadOnlyDictionary<string, BackupEntry> Entries => _entries;

    /// <summary>
    /// Files that hold bytes PoE Redux wrote, as far as the backup knows, and that Restore can undo. Added files stay
    /// while originals are lost, because a patched file may use them.
    /// </summary>
    public int PatchedCount => LostCount is var lost && lost > 0
        ? _entries.Values.Count(e => e.IsPatched && !e.Lost && !e.Created)
        : _entries.Values.Count(e => e.IsPatched);

    /// <summary>Patched files whose originals are gone.</summary>
    public int LostCount => _entries.Values.Count(e => e.Lost);

    private static string Prefix(PoeGame game) => game == PoeGame.PoE2 ? "poe2" : "poe1";

    private static string ManifestPath(string folder, string prefix) => Path.Combine(folder, prefix + ".backup.json");

    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>The backup of the install whose game file is <paramref name="install"/>, or null when it has none.</summary>
    public static BackupStore? Find(PoeGame game, string install) => Find(ReadAll(game, out var error), install, error);

    // An unreadable backup may be the one that is wanted: without a match, say so rather than report no backup.
    private static BackupStore? Find(List<BackupStore> stores, string install, Exception? error)
    {
        var found = stores.Find(s => s.Install is not null && SameFile(s.Install, install));
        if (found is null && error is not null)
            ExceptionDispatchInfo.Throw(error);
        return found;
    }

    /// <summary>
    /// Whether <see cref="Open"/> could give an install without a backup an existing one: a backup from an older
    /// version, or one whose game file is gone, as after moving the game.
    /// </summary>
    public static bool HasUnclaimed(PoeGame game) => ReadAll(game, out _).Exists(IsUnclaimed);

    private static bool IsUnclaimed(BackupStore store) => store.Install is null || !File.Exists(store.Install);

    /// <summary>
    /// The backup of the install whose game file is <paramref name="install"/>; a new, empty one when it has none.
    /// With <paramref name="index"/>, the index of that game file, an unclaimed backup is taken over if the game holds
    /// files it wrote.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The game holds files that belong to the backup of another game file, so patching it would take patched files
    /// for originals. It is a copy of that install, or the same one under another path.
    /// </exception>
    public static BackupStore Open(PoeGame game, string install, LibBundle3.Index? index = null)
    {
        install = Path.GetFullPath(install);
        var stores = ReadAll(game, out var error);
        if (Find(stores, install, error) is { } own)
            return own;

        if (index is not null)
        {
            var held = stores.FindAll(s => s.WroteTo(index));
            if (held is [var only] && IsUnclaimed(only))
            {
                only.Install = install;
                only.Save();
                return only;
            }
            if (held.Count > 0 && held.TrueForAll(s => s.LostCount > 0))
                throw new LostBackupException("This game holds patched files that have no backup. Verify the game files in your launcher, then apply again.");
            if (held.Count > 0)
                throw new OtherPathException(PatchedAs(held.Find(s => !IsUnclaimed(s))?.Install ?? held[0].Install));
        }

        var folder = BackupDirectory;
        for (var number = 2; stores.Exists(s => s._folder == folder) || (number > 2 && Directory.Exists(folder)); number++)
            folder = Path.Combine(BackupDirectory, $"{Prefix(game)}-{number}");
        return new BackupStore(game, folder, install, new(StringComparer.Ordinal), []);
    }

    /// <summary>
    /// The backup with the originals of the install that <paramref name="index"/> belongs to, or null. Unlike <see cref="Open"/> it
    /// changes nothing on the disk, and takes the backup of another path too, as for a copy of a patched game.
    /// </summary>
    internal static BackupStore? Peek(PoeGame game, string install, LibBundle3.Index index)
    {
        var stores = ReadAll(game, out var error, readOnly: true);
        return stores.Find(s => s.Install is not null && SameFile(s.Install, install))
            ?? stores.Find(s => s.WroteTo(index))
            ?? Find([], install, error);
    }

    /// <summary>
    /// Whether the game loads a file with bytes this backup recorded as written. The bundle alone does not tell:
    /// originals that were put back stay in PoE Redux's bundles too.
    /// </summary>
    private bool WroteTo(LibBundle3.Index index)
    {
        // Each check unpacks a file. The first almost always decides; more only help after an interrupted apply.
        const int MaxChecks = 50;
        var checks = 0;
        foreach (var (path, entry) in _entries)
        {
            if (!entry.IsPatched || !index.TryGetFile(path, out var record) || !PatchIndex.IsPatchedFile(record))
                continue;
            if (entry.Legacy || entry.Wrote(Hash(record.Read().Span)))
                return true;
            if (++checks == MaxChecks)
                break;
        }
        return false;
    }

    /// <summary>
    /// Whether the game that <paramref name="index"/> belongs to is patched by a backup that this account does not have.
    /// An install patched under the other game, or under another path, is known here, and reported where that is checked.
    /// </summary>
    internal InstallState StateOf(LibBundle3.Index index)
    {
        if (InstallMark.Read(index) is { } mark)
        {
            if (mark.Backup is null || mark.Backup == Id)
                return InstallState.Known;
            // An older version dropped the number from the list.
            if (Id is null && WroteTo(index))
                return InstallState.Known;
            return AllIds().Contains(mark.Backup) ? InstallState.Known : InstallState.PatchedElsewhere;
        }
        // An install that this account patched before there were marks gets one with the next apply.
        return _entries.Count == 0 && PatchIndex.UsesOurBundles(index) ? InstallState.MaybePatched : InstallState.Known;
    }

    private static IEnumerable<string?> AllIds() => Enum.GetValues<PoeGame>().SelectMany(g => ReadAll(g, out _)).Select(s => s.Id);

    /// <summary>Refuses work on an install whose originals this account does not have.</summary>
    /// <param name="confirmed">The user said that the game was restored, so <see cref="InstallState.MaybePatched"/> is fine.</param>
    /// <exception cref="PatchedElsewhereException">The game is patched by a backup of another account.</exception>
    /// <exception cref="MaybePatchedException">That cannot be told, and the user was not asked yet.</exception>
    internal void CheckMark(LibBundle3.Index index, bool confirmed)
    {
        switch (StateOf(index))
        {
            case InstallState.PatchedElsewhere:
                throw new PatchedElsewhereException();
            case InstallState.MaybePatched when !confirmed:
                throw new MaybePatchedException();
        }
        // A copy of an install of this account, from before that was patched again.
        if (InstallMark.Read(index)?.Backup is { } id && id != Id && ReadAll(Game, out _).Find(s => s.Id == id) is { Install: { } install })
            throw new OtherPathException(PatchedAs(install));
    }

    private static string PatchedAs(string? install) =>
        $"This game was patched as {install}, and its originals are kept there. Choose that file, or verify the game files in your launcher first.";

    /// <summary>
    /// Refuses work on an install that is patched under the other game. Patching over that takes patched files for
    /// originals, and restoring a file that was patched again since writes back the wrong bytes.
    /// </summary>
    /// <param name="restoring">Then only files of this backup matter: the other one can be restored later.</param>
    /// <exception cref="WrongGameException">The backup of the other game must be restored first.</exception>
    /// <exception cref="LostBackupException">The files are patched under the other game, and their originals are gone.</exception>
    internal void CheckOtherGame(LibBundle3.Index index, bool restoring)
    {
        var otherGame = Game == PoeGame.PoE1 ? PoeGame.PoE2 : PoeGame.PoE1;
        foreach (var other in ReadAll(otherGame, out _))
        {
            if (!IsUnclaimed(other) && !(Install is not null && SameFile(other.Install!, Install)))
                continue;
            var files = new List<(string Path, BackupEntry Entry, LibBundle3.Records.FileRecord Record)>();
            foreach (var (path, entry) in other._entries)
            {
                if (entry.Written.Count > 0 && (!restoring || Find(path) is { IsPatched: true })
                    && index.TryGetFile(path, out var record) && PatchIndex.IsPatchedFile(record))
                    files.Add((path, entry, record));
            }
            // Both games can have the same file with the same patch: what this backup wrote is its own.
            var foreign = 0;
            PatchRunner.ReadFiles(files.ConvertAll(f => f.Record), (i, bytes) =>
            {
                var hash = Hash(bytes);
                if (files[i].Entry.Wrote(hash) && Find(files[i].Path)?.Wrote(hash) != true)
                    Interlocked.Increment(ref foreign);
            });
            if (foreign == 0)
                continue;
            if (other.PatchedCount == 0)
                throw new LostBackupException("This game holds patched files that have no backup. Verify the game files in your launcher, then apply again.");
            var name = WrongGameException.ShortName(otherGame);
            throw new WrongGameException($"This install is patched as {name}. Choose {name} and click Restore original first.");
        }
    }

    // Windows paths: neither case nor the direction of a slash matters.
    private static bool SameFile(string a, string b)
    {
        static string Key(string path) => Path.GetFullPath(path).Replace('\\', '/');
        return Key(a).Equals(Key(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Every backup of <paramref name="game"/> that holds something. <paramref name="error"/> is the first read error.</summary>
    private static List<BackupStore> ReadAll(PoeGame game, out Exception? error, bool readOnly = false)
    {
        error = null;
        var stores = new List<BackupStore>();
        if (!Directory.Exists(BackupDirectory))
            return stores;
        foreach (var folder in Directory.GetDirectories(BackupDirectory, Prefix(game) + "-*").Order(StringComparer.Ordinal).Prepend(BackupDirectory))
        {
            try
            {
                if (Read(game, folder, readOnly) is { _entries.Count: > 0 } store)
                    stores.Add(store);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                error ??= e;
            }
        }
        return stores;
    }

    // Archives that cannot be opened are set aside as .broken, or only left out when readOnly.
    private static BackupStore Read(PoeGame game, string folder, bool readOnly)
    {
        var prefix = Prefix(game);
        var archives = GetArchives(folder, prefix);
        var entries = new Dictionary<string, BackupEntry>(StringComparer.Ordinal);

        var manifestPath = ManifestPath(folder, prefix);
        if (File.Exists(manifestPath))
        {
            var manifest = JsonSerializer.Deserialize(File.ReadAllText(manifestPath), BackupJson.Default.Manifest)
                ?? throw new InvalidDataException("The backup list is empty: " + manifestPath);
            var names = archives.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            manifest.Files.Remove(InstallMark.Path);
            foreach (var (path, entry) in manifest.Files)
            {
                // An entry whose archive is gone cannot be restored, but a patched file must not pass for an original.
                if (!entry.Created && !names.Contains(entry.Archive))
                {
                    if (!entry.IsPatched)
                        continue;
                    entry.Archive = "";
                }
                entries[path] = entry;
            }
            return new BackupStore(game, folder, manifest.Install, entries, archives) { Id = manifest.Id };
        }

        // Archives from before the backup list existed: every path is an original of unknown age. The oldest
        // archive that has a path holds its original.
        foreach (var archive in archives.ToList())
        {
            try
            {
                using var zip = ZipFile.OpenRead(archive);
                foreach (var e in zip.Entries)
                {
                    if (!e.FullName.EndsWith('/'))
                        entries.TryAdd(e.FullName, new BackupEntry { Archive = Path.GetFileName(archive) });
                }
            }
            catch (InvalidDataException)
            {
                if (!readOnly)
                    SetAside(archive);
                archives.Remove(archive);
            }
        }
        return new BackupStore(game, folder, null, entries, archives);
    }

    private static void SetAside(string archive)
    {
        try { File.Move(archive, archive + ".broken", true); } catch (IOException) { /* best effort */ }
    }

    // Oldest first.
    private static List<string> GetArchives(string folder, string prefix)
    {
        var archives = new List<(int Number, string Path)>();
        foreach (var path in Directory.GetFiles(folder, prefix + ".*"))
        {
            var number = GetArchiveNumber(Path.GetFileName(path), prefix);
            if (number > 0)
                archives.Add((number, path));
        }
        archives.Sort((a, b) => a.Number.CompareTo(b.Number));
        return archives.ConvertAll(a => a.Path);
    }

    // poe1.zip -> 1, poe1.7.zip -> 7, anything else -> 0
    private static int GetArchiveNumber(string fileName, string prefix)
    {
        if (fileName.Equals(prefix + ".zip", StringComparison.OrdinalIgnoreCase))
            return 1;
        if (!fileName.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase)
            || !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return 0;
        var number = fileName.AsSpan(prefix.Length + 1, fileName.Length - prefix.Length - 1 - ".zip".Length);
        return int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 1 ? n : 0;
    }

    public BackupEntry? Find(string path) => _entries.GetValueOrDefault(path);

    /// <summary>
    /// Original bytes of <paramref name="path"/>, compared with the hash in the backup list. A backup from before hashes
    /// were kept has none, and is used as it is. Thread-safe.
    /// </summary>
    /// <exception cref="DamagedOriginalException">The archive does not hold these bytes any more.</exception>
    public byte[] ReadOriginal(string path)
    {
        var entry = _entries[path];
        byte[] bytes;
        lock (_readLock)
        {
            if (_unreadable.TryGetValue(entry.Archive, out var known))
                throw new DamagedOriginalException(path, known);
            if (!_openArchives.TryGetValue(entry.Archive, out var zip))
            {
                try
                {
                    zip = ZipFile.OpenRead(Path.Combine(_folder, entry.Archive));
                    _ = zip.Entries.Count; // reads the list of files
                }
                catch (Exception e) when (IsDamage(e))
                {
                    zip?.Dispose();
                    _unreadable[entry.Archive] = e;
                    throw new DamagedOriginalException(path, e);
                }
                _openArchives[entry.Archive] = zip;
            }
            try { bytes = Read(zip, path); }
            catch (Exception e) when (IsDamage(e)) { throw new DamagedOriginalException(path, e); }
        }
        if (entry.Original is { } hash && hash != Hash(bytes))
            throw new DamagedOriginalException(path);
        return bytes;
    }

    internal static byte[] Read(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path) ?? throw new InvalidDataException("The archive has no copy of " + path + ".");
        using var stream = entry.Open();
        // The length may be damaged too, so it is only a hint.
        using var memory = new MemoryStream((int)Math.Clamp(entry.Length, 0, 16 * 1024 * 1024));
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    // Not every IOException: an archive that another program holds open is not damaged.
    internal static bool IsDamage(Exception e) =>
        e is InvalidDataException or EndOfStreamException
        || (e is IOException && (e.HResult & 0xFFFF) is 23 or 1117 && OperatingSystem.IsWindows()); // ERROR_CRC, ERROR_IO_DEVICE

    /// <summary>
    /// Records that the original of <paramref name="path"/> is damaged while the file is patched: it is lost, and its archive is
    /// kept as .broken for a bug report instead of being deleted.
    /// </summary>
    internal void MarkDamaged(string path)
    {
        var entry = _entries[path];
        _damaged.Add(entry.Archive);
        entry.Archive = "";
    }

    /// <summary>Closes the archives opened by <see cref="ReadOriginal"/>.</summary>
    public void CloseArchives()
    {
        lock (_readLock)
        {
            foreach (var zip in _openArchives.Values)
                zip.Dispose();
            _openArchives.Clear();
        }
    }

    /// <summary>Starts recording new originals in the next numbered archive.</summary>
    public BackupSession BeginSession()
    {
        Directory.CreateDirectory(_folder);
        // Left over from an apply that was interrupted before it finished.
        foreach (var temp in Directory.GetFiles(_folder, _prefix + ".*.zip.tmp"))
        {
            try { File.Delete(temp); } catch (IOException) { /* best effort */ }
        }
        var last = Archives.Count == 0 ? 0 : GetArchiveNumber(Path.GetFileName(Archives[^1]), _prefix);
        var next = last + 1;
        var archive = Path.Combine(_folder, next == 1 ? _prefix + ".zip" : $"{_prefix}.{next}.zip");
        return new BackupSession(archive);
    }

    /// <summary>Records that <paramref name="path"/> now holds bytes with hash <paramref name="written"/>.</summary>
    public void RecordWrite(string path, BackupEntry entry, string written)
    {
        entry.Written.Remove(written);
        entry.Written.Insert(0, written);
        if (entry.Written.Count > KeptWrites)
            entry.Written.RemoveRange(KeptWrites, entry.Written.Count - KeptWrites);
        _entries[path] = entry;
    }

    /// <summary>Records that <paramref name="path"/> holds its original bytes, with hash <paramref name="original"/>, again.</summary>
    public void RecordOriginal(string path, string original)
    {
        if (_entries.GetValueOrDefault(path) is not { } entry)
            return;
        entry.Written.Clear();
        entry.Original ??= original;
    }

    /// <summary>Drops the hash of the write before the last one; called once the index with the last write is saved.</summary>
    public void KeepLatestWrites()
    {
        foreach (var entry in _entries.Values)
        {
            if (entry.Written.Count > 1)
                entry.Written.RemoveRange(1, entry.Written.Count - 1);
        }
    }

    /// <summary>Forgets <paramref name="path"/>: the game replaced it, so its stored original is out of date.</summary>
    public void Forget(string path) => _entries.Remove(path);

    public void AddArchive(string archivePath)
    {
        if (!Archives.Contains(archivePath, StringComparer.OrdinalIgnoreCase))
            Archives.Add(archivePath);
    }

    /// <summary>
    /// Writes the backup list. Legacy entries are written with an empty original hash so the next run still
    /// treats them as legacy. Archives that no entry needs any more are deleted.
    /// </summary>
    public void Save()
    {
        Directory.CreateDirectory(_folder);
        var manifest = new BackupManifest
        {
            Version = ManifestVersion,
            Install = Install,
            Id = Id,
            Files = new SortedDictionary<string, BackupEntry>(_entries, StringComparer.Ordinal),
        };
        // Only for version 1.2.4, which then removes the mark when it restores. This version finds it by itself.
        if (Id is not null)
            manifest.Files[InstallMark.Path] = new BackupEntry { Archive = "", Created = true, Written = [Hash(new InstallMark(Id).Bytes)] };
        var path = ManifestPath(_folder, _prefix);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(manifest, BackupJson.Default.Manifest));
        File.Move(temp, path, true);

        CloseArchives();
        var used = _entries.Values.Select(e => e.Archive).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var archive in Archives.ToList())
        {
            if (used.Contains(Path.GetFileName(archive)))
                continue;
            if (_damaged.Contains(Path.GetFileName(archive)))
            {
                SetAside(archive);
                Archives.Remove(archive);
                continue;
            }
            try
            {
                File.Delete(archive);
                Archives.Remove(archive);
            }
            catch (IOException) { /* deleted next time */ }
        }
    }

    /// <summary>
    /// Deletes the originals and remembers which files are still patched, so that the next apply can refuse to take
    /// them for originals. Nothing is left when no file is patched.
    /// </summary>
    public void DeleteOriginals()
    {
        foreach (var (path, entry) in _entries.ToList())
        {
            if (!entry.IsPatched)
                _entries.Remove(path);
            else if (!entry.Created)
                entry.Archive = "";
        }
        if (LostCount == 0)
        {
            Delete();
            return;
        }
        Save();
        DeleteFiles(keepList: true);
    }

    /// <summary>
    /// Forgets the files with a lost original that the game does not load from PoE Redux's bundles any more, because
    /// the launcher or an update put its own version back. Returns whether anything was forgotten; it is not saved.
    /// </summary>
    internal bool ForgetReplacedLost(LibBundle3.Index index)
    {
        var replaced = _entries.Where(e => e.Value.Lost && !(index.TryGetFile(e.Key, out var record) && PatchIndex.IsPatchedFile(record)))
            .Select(e => e.Key).ToList();
        if (replaced.Count == 0)
            return false;
        // The index that brought the game's files back has no added files.
        replaced.AddRange(_entries.Where(e => e.Value.Created && !index.TryGetFile(e.Key, out _)).Select(e => e.Key));
        replaced.ForEach(Forget);
        return true;
    }

    /// <summary>
    /// Whether no file is patched any more and the game loads none of them from PoE Redux's bundles. A backup that a restore
    /// kept, because the game was damaged, has done its job then: the game's files were verified.
    /// </summary>
    internal bool IsDone(LibBundle3.Index index) => _entries.Count > 0 && !_entries.Any(e => e.Value.IsPatched
        || (index.TryGetFile(e.Key, out var record) && PatchIndex.IsPatchedFile(record)));

    /// <summary>Deletes every archive and the list of this backup. Other installs keep theirs.</summary>
    public void Delete() => DeleteFiles(keepList: false);

    private void DeleteFiles(bool keepList)
    {
        if (!Directory.Exists(_folder))
            return;
        foreach (var path in Directory.GetFiles(_folder, _prefix + ".*"))
        {
            var name = Path.GetFileName(path);
            if (GetArchiveNumber(name, _prefix) > 0
                || (!keepList && name.Equals(_prefix + ".backup.json", StringComparison.OrdinalIgnoreCase))
                || (_damaged.Count == 0 && name.EndsWith(".zip.broken", StringComparison.OrdinalIgnoreCase))
                || name.EndsWith(".zip.tmp", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".backup.json.tmp", StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(path); } catch (IOException) { /* best effort */ }
            }
        }
        if (_folder != BackupDirectory && !Directory.EnumerateFileSystemEntries(_folder).Any())
        {
            try { Directory.Delete(_folder); } catch (IOException) { /* best effort */ }
        }
    }
}

internal sealed class BackupManifest
{
    public int Version { get; set; }
    public string? Install { get; set; }
    public string? Id { get; set; }
    public SortedDictionary<string, BackupEntry> Files { get; set; } = new(StringComparer.Ordinal);
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BackupManifest), TypeInfoPropertyName = "Manifest")]
internal sealed partial class BackupJson : JsonSerializerContext;

/// <summary>
/// Originals recorded during one apply. They are written straight to a temporary file and become a
/// backup archive on <see cref="Commit"/>; disposing without committing discards them.
/// </summary>
public sealed class BackupSession : IDisposable
{
    // The hash of each original, by path.
    private readonly Dictionary<string, string> _added = new(StringComparer.Ordinal);
    private readonly string _tempPath;
    private FileStream? _stream;
    private ZipArchive? _zip;
    private bool _finished;

    internal BackupSession(string archivePath)
    {
        ArchivePath = archivePath;
        _tempPath = archivePath + ".tmp";
    }

    public string ArchivePath { get; }
    public string ArchiveName => Path.GetFileName(ArchivePath);

    /// <summary>Number of originals recorded in this session.</summary>
    public int Count => _added.Count;

    /// <summary>Stores the original bytes of <paramref name="path"/>. Not thread-safe.</summary>
    public void Add(string path, ReadOnlySpan<byte> original)
    {
        if (!_added.TryAdd(path, BackupStore.Hash(original)))
            return;
        if (_zip is null)
        {
            _stream = new FileStream(_tempPath, FileMode.Create, FileAccess.Write, FileShare.None);
            _zip = new ZipArchive(_stream, ZipArchiveMode.Create);
        }
        var entry = _zip.CreateEntry(path, CompressionLevel.Fastest);
        using var entryStream = entry.Open();
        entryStream.Write(original);
    }

    /// <summary>For tests: called with the finished archive before it is read back.</summary>
    internal static Action<string>? Written { get; set; }

    /// <summary>Finishes the archive, reads every original back, and gives it its final name.</summary>
    /// <returns>Whether an archive was written.</returns>
    /// <exception cref="InvalidDataException">The archive does not hold what was put into it. It is deleted.</exception>
    public bool Commit()
    {
        if (_finished)
            return false;
        if (_zip is null)
        {
            _finished = true;
            return false;
        }
        _zip.Dispose();
        _stream!.Dispose();
        _zip = null;
        _stream = null;
        Written?.Invoke(_tempPath);
        ReadBack(); // Dispose deletes the file if this fails
        _finished = true;
        File.Move(_tempPath, ArchivePath);
        return true;
    }

    // On several threads: with all patches on there are tens of thousands of originals. Each has its own reader.
    private void ReadBack()
    {
        var good = 0;
        try
        {
            Parallel.ForEach(_added.Chunk(Math.Max(256, _added.Count / System.Environment.ProcessorCount + 1)), chunk =>
            {
                using var zip = ZipFile.OpenRead(_tempPath);
                foreach (var (path, hash) in chunk)
                {
                    if (BackupStore.Hash(BackupStore.Read(zip, path)) == hash)
                        Interlocked.Increment(ref good);
                }
            });
        }
        catch (AggregateException e) when (e.InnerExceptions.All(BackupStore.IsDamage)) { /* counted as not good */ }
        if (good != _added.Count)
            throw new InvalidDataException("The new backup could not be read back, so no game file was changed. Check the drive that holds it.");
    }

    public void Dispose()
    {
        if (_finished)
            return;
        _finished = true;
        _zip?.Dispose();
        _stream?.Dispose();
        _zip = null;
        _stream = null;
        try { File.Delete(_tempPath); } catch (IOException) { /* best effort */ }
    }
}
