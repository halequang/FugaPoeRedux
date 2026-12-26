using PoeRedux.Helpers;
using PoeRedux.Models;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using static PoeRedux.Services.Phrase;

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

    /// <summary>
    /// Made from an archive because the list was damaged: the original is known, what the game holds is not yet. The first
    /// run that has the game's index finds that out (<see cref="BackupStore.ResolveRebuilt"/>). Kept in the list until then.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Rebuilt { get; set; }

    /// <summary>Whether the game file holds bytes PoE Redux wrote, as far as this entry knows.</summary>
    [JsonIgnore]
    public bool IsPatched => Legacy || Rebuilt || Written.Count > 0;

    /// <summary>
    /// The original is gone, because the backup was deleted while the file was patched. The entry only remembers that
    /// the file is patched, so that the next apply does not take it for an original.
    /// </summary>
    [JsonIgnore]
    public bool Lost => !Created && (Archive.Length == 0 || Missing);

    /// <summary>
    /// The archive is not in the backup folder now. It counts as lost, but the list goes on naming it: a drive may just not be
    /// connected, and then the original is back with it (BC-3).
    /// </summary>
    [JsonIgnore]
    public bool Missing { get; set; }

    public bool Wrote(string hash) => Written.Contains(hash, StringComparer.Ordinal);
}

/// <summary>The game holds patched files whose originals are gone, so nothing can be patched before they are replaced.</summary>
public sealed class LostBackupException(Phrase said) : SaidException(said);

/// <summary>The game was patched under another path, and the backup belongs to that one. Nothing was written.</summary>
public sealed class OtherPathException(Phrase said) : SaidException(said);

/// <summary>Originals in the backup are damaged, so nothing was patched. Restore puts the others back.</summary>
public sealed class DamagedBackupException(int files) : SaidException(
    (files == 1 ? T("1 original in the backup is damaged.") : T($"{files:N0} originals in the backup are damaged."))
    + " " + T("Click Restore original, then verify the game files in your launcher."));

/// <summary>
/// The game loads bytes from PoE Redux's own bundles that PoE Redux did not write, as after a power cut, so nothing was patched.
/// </summary>
public sealed class DamagedGameException(IReadOnlyList<string> files) : SaidException(
    T("The game's files are damaged. Verify the game files in your launcher, then apply again."))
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

    public static string BackupDirectory { get; set => field = AppFolder.Check(value); } = Path.Combine(AppFolder.Real, "Backups");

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
        _empty.UnionWith(archives.Where(a => new FileInfo(a) is { Exists: true, Length: 0 }).Select(a => Path.GetFileName(a)));
    }

    public PoeGame Game { get; }

    /// <summary>How the list of this backup was read: as saved, from the copy before the last save, or rebuilt from the archives.</summary>
    public BackupRepair Repair { get; private init; }

    // Whether the list on the disk is one this app could read, so that a save may keep it as the previous one (BR-1).
    private bool _listIsGood;

    /// <summary>The game file this backup belongs to, or null for a backup from a version that did not record it.</summary>
    public string? Install { get; private set; }

    /// <summary>
    /// The number that the game's <see cref="InstallMark"/> names this backup by, or null when it never wrote one. It is
    /// random, so that two accounts never use the same.
    /// </summary>
    internal string? Id { get; private set; }

    internal string EnsureId() => Id ??= Guid.NewGuid().ToString("N");

    /// <summary>The <see cref="BundleList.Fingerprint"/> of the game at the last Apply, or null when that version did not keep it (LL-1).</summary>
    public string? GameBundles { get; private set; }

    /// <summary>How many times in a row an Apply had to repeat the one before, without an update of the game in between.</summary>
    public int PutBack { get; private set; }

    /// <summary>Why files that this backup lists as patched are the game's own again.</summary>
    internal ReplacedBy WhoReplaced(LibBundle3.Index index) =>
        GameBundles is null ? ReplacedBy.Unknown
        : GameBundles != BundleList.Fingerprint(index) ? ReplacedBy.Update
        : PutBack > 0 ? ReplacedBy.LauncherAgain : ReplacedBy.Launcher;

    /// <summary>Remembers the game of an Apply that is done. <paramref name="replacedBy"/> is null when it found no replaced files.</summary>
    internal void RecordApply(LibBundle3.Index index, ReplacedBy? replacedBy)
    {
        var bundles = BundleList.Fingerprint(index);
        if (GameBundles != bundles)
            PutBack = 0;
        else if (replacedBy is ReplacedBy.Launcher or ReplacedBy.LauncherAgain)
            PutBack++;
        GameBundles = bundles;
        LastApplied = DateTime.UtcNow;
    }

    /// <summary>When an Apply last came to its end, in UTC, or null when that is not known or a Restore came after it (LR-3).</summary>
    public DateTime? LastApplied { get; private set; }

    /// <summary>The patches are out of the game. The list stays only when some files could not be restored, and must say so too.</summary>
    internal void RecordRestore()
    {
        if (LastApplied is null)
            return;
        LastApplied = null;
        Save();
    }

    // A date that is not valid is only not known: it must not make the whole list count as damaged.
    private static DateTime? ReadDate(string? text) =>
        DateTime.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date) ? date : null;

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

    /// <summary>Patched files whose archive the list names, and that is not there or empty (BC-1).</summary>
    public int MissingCount => _entries.Values.Count(e => e.IsPatched && IsOutOfReach(e));

    // Archives without a single byte. Reading one says it is damaged, but nothing in it can come back.
    private readonly HashSet<string> _empty = new(StringComparer.OrdinalIgnoreCase);

    internal bool IsOutOfReach(BackupEntry entry) => !entry.Created && (entry.Missing || _empty.Contains(entry.Archive));

    /// <summary>Patched files whose originals are gone.</summary>
    public int LostCount => _entries.Values.Count(e => e.Lost);

    internal static string Prefix(PoeGame game) => game == PoeGame.PoE2 ? "poe2" : "poe1";

    private static string ManifestPath(string folder, string prefix) => Path.Combine(folder, prefix + ".backup.json");

    private static string PreviousPath(string folder, string prefix) => ManifestPath(folder, prefix) + ".previous";

    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>The backup of the install whose game file is <paramref name="install"/>, or null when it has none.</summary>
    public static BackupStore? Find(PoeGame game, string install) => Find(ReadAll(game, out var error), install, error);

    // An unreadable backup may be the one that is wanted: without a match, say so rather than report no backup.
    private static BackupStore? Find(List<BackupStore> stores, string install, Exception? error)
    {
        var found = stores.Find(s => s.Install is not null && SameFile(s.Install, install))
            // A list rebuilt from the archives may not know its game file. With one such backup, it is the one (BR-2).
            ?? (stores.FindAll(s => s.Install is null && s.Repair == BackupRepair.Rebuilt) is [var rebuilt] ? rebuilt : null);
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
    public static BackupStore Open(PoeGame game, string install, LibBundle3.Index? index = null) => Open(game, install, index, readOnly: false);

    /// <summary>
    /// As <see cref="Open"/>, for a run that only tries (TF-1): the same backup, found the same way, but nothing on the
    /// disk changes. A damaged list is not set aside, and a backup that is claimed is not saved. Throw it away after the run.
    /// </summary>
    public static BackupStore OpenToTry(PoeGame game, string install, LibBundle3.Index index) => Open(game, install, index, readOnly: true);

    private static BackupStore Open(PoeGame game, string install, LibBundle3.Index? index, bool readOnly)
    {
        install = Path.GetFullPath(install);
        var stores = ReadAll(game, out var error, readOnly);
        // A rebuilt list without its game file is taken for the one that is wanted only if this game holds what it wrote: another
        // install would use up its originals (BI-5).
        if (Find(stores, install, error) is { } own && (own.Install is not null || index is null || own.WroteTo(index)))
        {
            // The next save names it, or the list would belong to nobody from then on.
            if (index is not null)
                own.Install ??= install;
            return own;
        }

        if (index is not null)
        {
            var held = stores.FindAll(s => s.WroteTo(index));
            if (held is [var only] && IsUnclaimed(only))
            {
                only.ResolveRebuilt(index);
                only.Install = install;
                if (!readOnly)
                    only.Save();
                return only;
            }
            if (held.Count > 0 && held.TrueForAll(s => s.LostCount > 0))
                throw new LostBackupException(T("This game holds patched files that have no backup. Verify the game files in your launcher, then apply again."));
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
        // Without hashes, originals that were put back look like patched files. An archive that was left without a list, by a
        // run that stopped before it wrote one, would then write originals from before an update into a restored game.
        var restored = InstallMark.Read(index) is { Backup: null };
        foreach (var (path, entry) in _entries)
        {
            if (!entry.IsPatched || !index.TryGetFile(path, out var record) || !PatchIndex.IsPatchedFile(record))
                continue;
            if (restored && (entry.Legacy || entry.Rebuilt))
                continue;
            if (entry.Legacy)
                return true;
            var hash = Hash(record.Read().Span);
            if (entry.Rebuilt ? hash != entry.Original : entry.Wrote(hash))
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

    private static Phrase PatchedAs(string? install) =>
        T($"This game was patched as {install}, and its originals are kept there. Choose that file, or verify the game files in your launcher first.");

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
                throw new LostBackupException(T("This game holds patched files that have no backup. Verify the game files in your launcher, then apply again."));
            var name = WrongGameException.ShortName(otherGame);
            throw new WrongGameException(T($"This install is patched as {name}. Choose {name} and click Restore original first."));
        }
    }

    // Windows paths: neither case nor the direction of a slash matters.
    internal static bool SameFile(string a, string b)
    {
        static string Key(string path) => Path.GetFullPath(path).Replace('\\', '/');
        return Key(a).Equals(Key(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The folders that can hold a backup of <paramref name="game"/>.</summary>
    internal static IEnumerable<string> Folders(PoeGame game) => !Directory.Exists(BackupDirectory) ? []
        : Directory.GetDirectories(BackupDirectory, Prefix(game) + "-*").Order(StringComparer.Ordinal).Prepend(BackupDirectory);

    /// <summary>Every backup of <paramref name="game"/>, without repairing any. A backup that cannot be read is an error.</summary>
    internal static IReadOnlyList<BackupStore> All(PoeGame game)
    {
        var stores = ReadAll(game, out var error, readOnly: true);
        if (error is not null)
            ExceptionDispatchInfo.Throw(error);
        return stores;
    }

    /// <summary>
    /// The game files among <paramref name="installs"/> that PoeRedux patched, from the backup lists alone (SW-8). A backup
    /// without a patched file does not count, and one that cannot be read is left out: nothing is said about its install (SW-7).
    /// </summary>
    public static IReadOnlySet<string> PatchedAmong(PoeGame game, IEnumerable<string> installs)
    {
        var patched = ReadAll(game, out _, readOnly: true).Where(s => s._entries.Values.Any(e => e.IsPatched)).Select(s => s.Install).OfType<string>().ToList();
        return installs.Where(i => patched.Exists(p => SameFile(p, i))).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Every backup of <paramref name="game"/> that holds something. <paramref name="error"/> is the first read error.</summary>
    private static List<BackupStore> ReadAll(PoeGame game, out Exception? error, bool readOnly = false)
    {
        error = null;
        var stores = new List<BackupStore>();
        if (!Directory.Exists(BackupDirectory))
            return stores;
        foreach (var folder in Folders(game))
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
        var (manifest, repair, salvagedInstall) = ReadList(folder, prefix, readOnly);
        if (manifest is not null)
        {
            var names = archives.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            manifest.Files.Remove(InstallMark.Path);
            foreach (var (path, entry) in manifest.Files)
            {
                // An entry whose archive is gone cannot be restored, but a patched file must not pass for an original.
                if (!entry.Created && !names.Contains(entry.Archive))
                {
                    if (!entry.IsPatched)
                        continue;
                    entry.Missing = entry.Archive.Length > 0;
                }
                entries[path] = entry;
            }
            // The previous list does not know the originals of the last run; their archives do. Without hashes they
            // count as patched, as in a rebuilt list.
            // An archive that cannot be opened stays, so that Restore counts its files as damaged.
            var unread = repair == BackupRepair.Previous ? RebuildFromArchives(entries, archives) : [];
            return new BackupStore(game, folder, manifest.Install, entries, archives)
                { _unread = unread, Id = manifest.Id, GameBundles = manifest.GameBundles, PutBack = Math.Max(0, manifest.PutBack),
                    // The list before the last save may be from the Apply before.
                    LastApplied = repair == BackupRepair.None ? ReadDate(manifest.LastAppliedUtc) : null, Repair = repair, _listIsGood = repair == BackupRepair.None };
        }

        List<string> unreadable = [];
        if (repair == BackupRepair.Rebuilt)
            unreadable = RebuildFromArchives(entries, archives);
        else
            AddFromArchives(entries, archives, readOnly);
        // Without any list, these are archives of a version from before there was one. Otherwise the list was damaged.
        return new BackupStore(game, folder, salvagedInstall, entries, archives) { Repair = repair, _unread = unreadable };
    }

    // Archives without a list that names their files: every path is an original of unknown age. The oldest archive that
    // has a path holds its original. Archives that cannot be opened are set aside, or only left out when readOnly.
    private static void AddFromArchives(Dictionary<string, BackupEntry> entries, List<string> archives, bool readOnly)
    {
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
    }

    /// <summary>
    /// Entries from the archives for a damaged list (BR-1, BR-2). The newest archive that has a path holds its original: a
    /// path is backed up again only when the game replaced the file. An entry of the previous list that names an older
    /// archive is out of date, so it is made again too. Each entry gets the hash of its original, so that the run can tell
    /// a patched file from an original or one the game replaced. An archive that cannot be opened stays, so that Restore
    /// counts its files as damaged.
    /// </summary>
    /// <returns>The names of the archives that cannot be opened. What only they hold is not listed.</returns>
    private static List<string> RebuildFromArchives(Dictionary<string, BackupEntry> entries, List<string> archives)
    {
        var unread = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in Enumerable.Reverse(archives))
        {
            var name = Path.GetFileName(archive);
            try
            {
                using var zip = ZipFile.OpenRead(archive);
                foreach (var e in zip.Entries)
                {
                    if (e.FullName.EndsWith('/') || !seen.Add(e.FullName))
                        continue;
                    if (entries.TryGetValue(e.FullName, out var listed) && (listed.Created || listed.Archive == name))
                        continue;
                    entries[e.FullName] = new BackupEntry { Archive = name, Original = Hash(Read(zip, e.FullName)), Rebuilt = true };
                }
            }
            catch (Exception e) when (IsDamage(e)) { unread.Add(name); }
        }
        return unread;
    }

    /// <summary>
    /// Finds out what the game holds for each entry made from an archive: its original, bytes PoE Redux wrote, which are in
    /// its own bundles, or a file the game replaced, which is forgotten. Then the run decides as with a whole list.
    /// </summary>
    internal void ResolveRebuilt(LibBundle3.Index index)
    {
        foreach (var (path, entry) in _entries.Where(e => e.Value.Rebuilt).ToList())
        {
            entry.Rebuilt = false;
            if (!index.TryGetFile(path, out var record))
            {
                Forget(path);
                continue;
            }
            var hash = Hash(record.Read().Span);
            if (hash == entry.Original)
                entry.Written.Clear();
            else if (PatchIndex.IsPatchedFile(record))
                entry.Written = [hash];
            else
                Forget(path);
        }
        if (_unread.Count > 0)
            ListUnknown(index);
    }

    // Archives that could not be opened while the list was made again, until the first run with the game's index.
    private List<string> _unread = [];

    // The files of those archives are in no list. Each file that the game loads from PoE Redux's bundles and that nobody knows
    // may be one, so it counts as patched without a backup: Apply stops, and Restore keeps the list (CO-4, CO-5).
    private void ListUnknown(LibBundle3.Index index)
    {
        // An archive that the list names is dealt with when its first original is read.
        var known = _entries.Values.Select(e => e.Archive).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _damaged.UnionWith(_unread.Where(a => !known.Contains(a)));
        _unread = [];
        if (!index.Files.Values.Any(f => f.Path is not null))
            index.ParsePaths();
        // An added file is not in the game's list of paths, and nothing is lost with it.
        foreach (var record in index.Files.Values.Where(f => f.Path is not null && PatchIndex.IsPatchedFile(f) && !_entries.ContainsKey(f.Path)))
            _entries[record.Path] = new BackupEntry { Archive = "", Written = [Hash(record.Read().Span)] };
    }

    /// <summary>
    /// The backup list, or the one before it when the list cannot be read (BR-1). A damaged list is set aside as .damaged
    /// and never overwritten (BR-4). Null with <see cref="BackupRepair.Rebuilt"/> when neither can be read (BR-2), with the
    /// game file when the damaged text still names it; null with <see cref="BackupRepair.None"/> when there is no list.
    /// </summary>
    private static (BackupManifest? List, BackupRepair Repair, string? Install) ReadList(string folder, string prefix, bool readOnly)
    {
        var current = ManifestPath(folder, prefix);
        var previous = PreviousPath(folder, prefix);
        string damaged;
        if (File.Exists(current))
        {
            damaged = File.ReadAllText(current);
            if (Parse(damaged) is { } manifest)
                return (manifest, BackupRepair.None, null);
            if (!readOnly)
                KeepDamaged(current);
        }
        else if (Directory.GetFiles(folder, prefix + ".backup.json.damaged*").OrderBy(File.GetLastWriteTimeUtc).LastOrDefault() is { } aside)
        {
            damaged = File.ReadAllText(aside); // set aside by an earlier read
        }
        else if (File.Exists(previous))
        {
            damaged = ""; // deleted by hand
        }
        else
        {
            return (null, BackupRepair.None, null); // no list: nothing, or archives of a version from before lists
        }

        if (File.Exists(previous) && Parse(File.ReadAllText(previous)) is { } older)
            return (older, BackupRepair.Previous, null);
        return (null, BackupRepair.Rebuilt, SalvageInstall(damaged));
    }

    private static BackupManifest? Parse(string text)
    {
        try { return JsonSerializer.Deserialize(text, BackupJson.Default.Manifest); }
        catch (JsonException) { return null; }
    }

    // Never over an earlier one: each damaged list may be needed for a bug report.
    private static void KeepDamaged(string list)
    {
        var target = list + ".damaged";
        for (var n = 2; File.Exists(target); n++)
            target = $"{list}.damaged{n}";
        BusyFile.Move(list, target, overwrite: false, BusyFile.ShortPatience);
    }

    // The game file of a damaged list, if its text still holds it whole.
    private static string? SalvageInstall(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text, "\"install\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\")");
        if (!match.Success)
            return null;
        try { return JsonSerializer.Deserialize<string>(match.Groups[1].Value, BackupJson.Default.String); }
        catch (JsonException) { return null; }
    }

    private static void SetAside(string archive)
    {
        try { BusyFile.Move(archive, archive + ".broken", overwrite: true, BusyFile.ShortPatience); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* best effort */ }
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

    /// <summary>Closes the archives and lets those that could not be opened be tried again.</summary>
    internal void ForgetReads()
    {
        CloseArchives();
        lock (_readLock)
            _unreadable.Clear();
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
            BusyFile.TryDelete(temp);
        var last = Archives.Count == 0 ? 0 : GetArchiveNumber(Path.GetFileName(Archives[^1]), _prefix);
        var next = last + 1;
        var archive = Path.Combine(_folder, next == 1 ? _prefix + ".zip" : $"{_prefix}.{next}.zip");
        return new BackupSession(archive);
    }

    /// <summary>Deletes the archive of a run whose list could not be saved.</summary>
    internal void DropArchive(string archivePath)
    {
        CloseArchives();
        Archives.Remove(archivePath);
        BusyFile.TryDelete(archivePath);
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
    /// <param name="beforeGame">The game changes next, so the list and the archive before it must be found after a power cut.</param>
    public void Save(bool beforeGame = false)
    {
        Directory.CreateDirectory(_folder);
        var manifest = new BackupManifest
        {
            Version = ManifestVersion,
            Install = Install,
            Id = Id,
            GameBundles = GameBundles,
            PutBack = PutBack,
            LastAppliedUtc = LastApplied?.ToString("O", CultureInfo.InvariantCulture),
            Files = new SortedDictionary<string, BackupEntry>(_entries, StringComparer.Ordinal),
        };
        // Only for version 1.2.4, which then removes the mark when it restores. This version finds it by itself.
        if (Id is not null)
            manifest.Files[InstallMark.Path] = new BackupEntry { Archive = "", Created = true, Written = [Hash(new InstallMark(Id).Bytes)] };
        var list = ManifestPath(_folder, _prefix);
        // The list before this save stays as the previous one, but only a list that could be read (BR-1).
        if (_listIsGood && File.Exists(list))
        {
            try { File.Copy(list, PreviousPath(_folder, _prefix), overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the save matters more */ }
        }
        BusyFile.WriteToDisk(list, JsonSerializer.Serialize(manifest, BackupJson.Default.Manifest), BusyFile.RunPatience);
        if (beforeGame)
            BusyFile.FlushName(list);
        _listIsGood = true;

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
            if (BusyFile.TryDelete(archive)) // otherwise next time
                Archives.Remove(archive);
        }
    }

    // Beside the list and not in it, so that older versions still read their list (NF-3).
    private string PatchesPath => Path.Combine(_folder, _prefix + ".patched-by.json");

    // Enough to tell two writes of one file apart.
    private const int ShortHash = 16;

    /// <summary>
    /// Remembers which patches changed each file, for <see cref="PatchesOf"/>. Called when the list of the same Apply is saved.
    /// Each file has the start of the hash that was written: after an Apply of a version that does not write this file, it says
    /// nothing instead of something wrong. An Apply does not fail because of it.
    /// </summary>
    internal void SavePatches(IEnumerable<(string Path, IEnumerable<string> Patches)> files)
    {
        var patches = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (path, ids) in files)
        {
            if (Find(path) is { Written: [var written, ..] })
                patches[path] = [written[..ShortHash], .. ids];
        }
        try
        {
            if (patches.Count > 0)
                BusyFile.Write(PatchesPath, JsonSerializer.Serialize(patches, BackupJson.Default.PatchedBy), BusyFile.ShortPatience);
            else
                BusyFile.TryDelete(PatchesPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the hashes tell that an older one is out of date */ }
    }

    /// <summary>The ids of the patches that made <paramref name="path"/> what it is now, or none when that is not known.</summary>
    public IReadOnlyList<string> PatchesOf(string path)
    {
        if (Find(path) is not { IsPatched: true } entry)
            return [];
        try
        {
            return File.Exists(PatchesPath)
                && JsonSerializer.Deserialize(File.ReadAllText(PatchesPath), BackupJson.Default.PatchedBy)?.GetValueOrDefault(path) is [var written, .. var ids]
                && entry.Written.Exists(w => w[..Math.Min(ShortHash, w.Length)] == written) ? ids : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    /// <summary>
    /// Deletes the originals and remembers which files are still patched, so that the next apply can refuse to take
    /// them for originals. Nothing is left when no file is patched.
    /// </summary>
    /// <param name="keepMissing">Goes on naming archives that are out of reach now, so that their originals can still come back.</param>
    public void DeleteOriginals(bool keepMissing = false)
    {
        foreach (var (path, entry) in _entries.ToList())
        {
            if (!entry.IsPatched)
                _entries.Remove(path);
            else if (!entry.Created && !(keepMissing && entry.Missing))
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

    // The files that deleting the originals removes, besides the small list.
    private bool HoldsOriginals(string name) => GetArchiveNumber(name, _prefix) > 0
        || (_damaged.Count == 0 && name.EndsWith(".zip.broken", StringComparison.OrdinalIgnoreCase))
        || name.EndsWith(".zip.tmp", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The bytes that <see cref="DeleteOriginals"/> frees, read from the file system without opening an archive (BZ-3). 0 when that fails.
    /// </summary>
    public long ArchiveBytes()
    {
        try
        {
            return new DirectoryInfo(_folder).EnumerateFiles(_prefix + ".*").Where(f => HoldsOriginals(f.Name)).Sum(f => f.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    private void DeleteFiles(bool keepList)
    {
        if (!Directory.Exists(_folder))
            return;
        foreach (var path in Directory.GetFiles(_folder, _prefix + ".*"))
        {
            var name = Path.GetFileName(path);
            if (HoldsOriginals(name)
                || (!keepList && name.Equals(_prefix + ".backup.json", StringComparison.OrdinalIgnoreCase))
                || name.StartsWith(_prefix + ".patched-by.json", StringComparison.OrdinalIgnoreCase) // and its .tmp
                // It names originals that are gone now, also when the list stays.
                || name.Equals(_prefix + ".backup.json.previous", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".backup.json.tmp", StringComparison.OrdinalIgnoreCase))
            {
                BusyFile.TryDelete(path);
            }
        }
        if (_folder != BackupDirectory && !Directory.EnumerateFileSystemEntries(_folder).Any())
        {
            try { Directory.Delete(_folder); } catch (IOException) { /* best effort */ }
        }
    }
}

/// <summary>How a backup list was read.</summary>
public enum BackupRepair
{
    /// <summary>As it was saved.</summary>
    None,
    /// <summary>The list was damaged, so the one from before the last save was used.</summary>
    Previous,
    /// <summary>No list could be read, so it was made from the archives. It cannot tell a game update from a patch.</summary>
    Rebuilt,
}

internal sealed class BackupManifest
{
    public int Version { get; set; }
    public string? Install { get; set; }
    public string? Id { get; set; }
    public string? GameBundles { get; set; }
    public int PutBack { get; set; }
    public string? LastAppliedUtc { get; set; }
    public SortedDictionary<string, BackupEntry> Files { get; set; } = new(StringComparer.Ordinal);
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BackupManifest), TypeInfoPropertyName = "Manifest")]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Dictionary<string, string[]>), TypeInfoPropertyName = "PatchedBy")]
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

    /// <summary>The archive has its final name.</summary>
    public bool IsCommitted { get; private set; }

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
            _zip = new ZipArchive(_stream, ZipArchiveMode.Create, leaveOpen: true);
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
    /// <exception cref="OperationCanceledException">It was stopped before the archive had its final name. It is deleted.</exception>
    public bool Commit(CancellationToken stop = default)
    {
        stop.ThrowIfCancellationRequested();
        if (_finished)
            return false;
        if (_zip is null)
        {
            _finished = true;
            return false;
        }
        _zip.Dispose();
        // On the drive before the game changes: after a power cut these are the only originals. Reading back sees the cache too.
        BusyFile.FlushToDisk(_stream!);
        _stream!.Dispose();
        _zip = null;
        _stream = null;
        Written?.Invoke(_tempPath);
        ReadBack(stop); // Dispose deletes the file if this fails
        _finished = true;
        BusyFile.Move(_tempPath, ArchivePath, overwrite: false, BusyFile.RunPatience);
        IsCommitted = true;
        return true;
    }

    // On several threads: with all patches on there are tens of thousands of originals. Each has its own reader.
    private void ReadBack(CancellationToken stop)
    {
        var good = 0;
        try
        {
            Parallel.ForEach(_added.Chunk(Math.Max(256, _added.Count / System.Environment.ProcessorCount + 1)), chunk =>
            {
                using var zip = ZipFile.OpenRead(_tempPath);
                foreach (var (path, hash) in chunk)
                {
                    stop.ThrowIfCancellationRequested();
                    if (BackupStore.Hash(BackupStore.Read(zip, path)) == hash)
                        Interlocked.Increment(ref good);
                }
            });
        }
        catch (AggregateException e) when (e.InnerExceptions.All(BackupStore.IsDamage)) { /* counted as not good */ }
        catch (AggregateException) when (stop.IsCancellationRequested) { }
        stop.ThrowIfCancellationRequested();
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
        BusyFile.TryDelete(_tempPath);
    }
}
