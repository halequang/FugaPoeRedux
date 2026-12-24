using LibBundledGGPK3;
using PoeRedux.Models;
using System.Runtime.CompilerServices;

namespace PoeRedux.Services;

/// <param name="Replaced">Patched files the game replaced.</param>
/// <param name="FileGame">The game the file is from, or null when that is not clear.</param>
/// <param name="State">Whether the game is patched without a backup here.</param>
public sealed record InstallCheck(BackupStore Backup, int Replaced, PoeGame? FileGame, InstallState State)
{
    /// <summary>Patched files that the game still loads and that Restore can put back.</summary>
    public int StillPatched { get; init; }

    /// <summary>Why files were replaced. It means nothing when none were.</summary>
    public ReplacedBy ReplacedBy { get; init; }

    /// <summary>A hash of the game's own bundles, which only an update changes.</summary>
    public string? GameBundles { get; init; }
}

public static class GameIndex
{
    /// <summary>Whether <paramref name="path"/> names a file PoE Redux can open: Content.ggpk or _.index.bin.</summary>
    public static bool IsSupported(string path) =>
        path.EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Opens the game index of a Steam or Epic install (_.index.bin) or a standalone one (Content.ggpk),
    /// runs <paramref name="action"/> on it, and gives the memory it used back to Windows.
    /// </summary>
    /// <param name="parsePaths">
    /// Whether to read the file paths. Apply needs them to build the file tree. Restore finds files by
    /// path hash and skips this, which saves 2 s on PoE 1 and 3.5 s on PoE 2.
    /// </param>
    public static T Use<T>(string path, bool parsePaths, Func<LibBundle3.Index, T> action) =>
        WithCleanup(() => OpenAndRun(path, parsePaths, action));

    internal static T ReadOnly<T>(string path, Func<LibBundle3.Index, T> read) =>
        WithCleanup(() => OpenReadOnly(path, read));

    // Release the index and decoded resources after the frame holding them has returned.
    private static T WithCleanup<T>(Func<T> run)
    {
        try
        {
            return run();
        }
        finally
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        }
    }

    // Kept out of line, so that nothing in Use still points to the index during the collection.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T OpenAndRun<T>(string path, bool parsePaths, Func<LibBundle3.Index, T> action)
    {
        if (path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
        {
            using var index = new PatchIndex(path);
            if (parsePaths)
                index.ParsePaths();
            return action(index);
        }

        if (path.EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase))
        {
            if (UnfinishedRun.IsPending(path))
                throw new UnfinishedRunException();
            using var ggpk = new PatchArchive(path);
            using var stream = ggpk.OpenIndex(out var factory);
            using var index = new PatchIndex(stream, factory, ggpk);
            if (parsePaths)
                index.ParsePaths();
            return action(index);
        }

        throw new InvalidDataException("The selected file is neither Content.ggpk nor _.index.bin.");
    }

    /// <summary>
    /// The bytes of each file in <paramref name="gamePaths"/>, null for a file the game does not have. The index is
    /// opened for reading and shared, and files are found by path hash without building the path list, so this is
    /// quick and the game may be running.
    /// </summary>
    public static Dictionary<string, byte[]?> ReadFiles(string path, IReadOnlyList<string> gamePaths)
        => OpenReadOnly(path, index => gamePaths.ToDictionary(
            p => p,
            p => index.TryGetFile(p, out var record) ? record.Read().ToArray() : null,
            StringComparer.Ordinal));

    /// <summary>
    /// How many of the files <paramref name="backup"/> lists as patched the game no longer loads from PoE Redux's
    /// bundles, because an update or the launcher put its own version back. Only the index is read, and it is opened
    /// for reading and shared, so the game may be running.
    /// </summary>
    public static int CountReplaced(string path, BackupStore backup) => ReadOnly(path, index => CountReplaced(index, backup));

    /// <summary>
    /// What the window needs to know of the install at <paramref name="path"/>: its backup, which may be one it takes over (see
    /// <see cref="BackupStore.Open"/>), and how many of its files were replaced, as <see cref="CountReplaced(string, BackupStore)"/> says.
    /// Replaced files whose originals were lost are not counted but forgotten: there is nothing to apply again. Last, the game the file is from.
    /// </summary>
    public static InstallCheck Check(string path, PoeGame game) => path.EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase) && UnfinishedRun.IsPending(path)
        ? new InstallCheck(BackupStore.Open(game, path), 0, null, InstallState.Unfinished) // the index may not open
        : ReadOnly(path, index =>
    {
        var backup = BackupStore.Open(game, path, index);
        if (backup.ForgetReplacedLost(index))
        {
            if (backup.Entries.Count > 0)
                backup.Save();
            else
                backup.Delete();
        }
        else if (backup.IsDone(index))
        {
            backup.Delete();
            backup = BackupStore.Open(game, path, index);
        }
        return new InstallCheck(backup, CountReplaced(index, backup), GameOf(index), backup.StateOf(index))
        {
            StillPatched = backup.Entries.Count(e => e.Value.IsPatched && !e.Value.Lost && index.TryGetFile(e.Key, out var record) && PatchIndex.IsPatchedFile(record)),
            ReplacedBy = backup.WhoReplaced(index),
            GameBundles = BundleList.Fingerprint(index),
        };
    });

    /// <summary>The game that the file at <paramref name="path"/> is from, or null when that is not clear. It only reads.</summary>
    public static PoeGame? FindGame(string path) => ReadOnly(path, GameOf);

    /// <summary>
    /// The game <paramref name="index"/> is from, or null when that is not clear. PoE 2 keeps its tables under
    /// data/balance and PoE 1 directly under data, by the paths this app reads in each; files are found by path hash.
    /// </summary>
    internal static PoeGame? GameOf(LibBundle3.Index index)
    {
        bool Has(string folder) => Tables.Any(t => index.TryGetFile(folder + t + ".datc64", out _));
        return (Has("data/"), Has("data/balance/")) switch
        {
            (true, false) => PoeGame.PoE1,
            (false, true) => PoeGame.PoE2,
            _ => null,
        };
    }

    // Several, so that one renamed table does not matter.
    private static readonly string[] Tables = ["stats", "words", "itemvisualidentity", "minimapicons"];

    internal static int CountReplaced(LibBundle3.Index index, BackupStore backup) =>
        backup.Entries.Count(e => e.Value.IsPatched && (index.TryGetFile(e.Key, out var record)
            ? !PatchIndex.IsPatchedFile(record)
            // An update drops the files PoE Redux added. A file the game itself removed cannot be patched again.
            : e.Value.Created));

    internal static byte[] ReadRequired(this LibBundle3.Index index, string path) =>
        index.TryGetFile(path, out var file) ? file.Read().ToArray()
            : throw new InvalidDataException($"The game has no {path}.");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T OpenReadOnly<T>(string path, Func<LibBundle3.Index, T> read)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (path.EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase))
        {
            using var ggpk = new BundledGGPK(stream, false, false);
            return read(ggpk.Index);
        }
        using var index = new LibBundle3.Index(stream, false, false, new SharedBundleFactory(Path.GetDirectoryName(Path.GetFullPath(path))!));
        return read(index);
    }

    /// <summary>Opens bundles read-only and lets a running game keep them open.</summary>
    private sealed class SharedBundleFactory(string root) : LibBundle3.IBundleFactory
    {
        public LibBundle3.Bundle GetBundle(LibBundle3.Records.BundleRecord record) => new(
            new FileStream(Path.Combine(root, record.Path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
            false, record);

        public Stream CreateBundle(string bundlePath) => throw new NotSupportedException("The game files are opened read-only.");

        public bool DeleteBundle(string bundlePath) => throw new NotSupportedException("The game files are opened read-only.");
    }
}
