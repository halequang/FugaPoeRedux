using PoeRedux.Helpers;
using System.Security.Cryptography;
using System.Text;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>The last run stopped while it wrote to Content.ggpk, so the game cannot be used before <see cref="UnfinishedRun.Repair"/>.</summary>
public sealed class UnfinishedRunException() : SaidException(Text)
{
    /// <summary>What the window says, beside the button that repairs.</summary>
    public static readonly Phrase Text = T("The last run did not finish. Repair the game.");
}

/// <summary>
/// The journal of a change to Content.ggpk (see <see cref="HeldStream"/>): it is there only while the change is written. The
/// file holds the new bytes of each page, and a hash of each old sector to tell whether the game was updated since. Its last
/// 32 bytes are a hash of the rest: without it the change had not begun.
/// </summary>
public static class UnfinishedRun
{
    private static readonly byte[] Magic = "PoeReduxRun1"u8.ToArray();
    private const int Sector = 512; // a drive writes at least this much whole
    private const int HashSize = 8;

    internal delegate void Reader(Span<byte> buffer, long at);

    internal static string JournalOf(string path) => Path.Combine(BackupStore.BackupDirectory,
        "unfinished-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())), 0, 8) + ".bin");

    /// <summary>
    /// Whether the last run on the game at <paramref name="path"/> stopped while it wrote. A journal that is not whole, or that
    /// is of a game that was updated or verified since, is deleted (WI-6).
    /// </summary>
    public static bool IsPending(string path)
    {
        var journal = JournalOf(path);
        if (!File.Exists(journal))
            return false;
        if (Read(journal, path) is { } run)
        {
            using var game = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (run.Fits(game))
                return true;
        }
        BusyFile.TryDelete(journal); // otherwise next time
        return false;
    }

    /// <summary>Finishes the change. The game then has every file of that run, and the backup knows them.</summary>
    /// <returns>Whether there was one to finish.</returns>
    public static bool Repair(string path)
    {
        if (!IsPending(path) || Read(JournalOf(path), path) is not { } run)
            return false;
        using (var game = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1, FileOptions.RandomAccess))
            Finish(game, run.Length, run.Changes);
        BusyFile.TryDelete(JournalOf(path), BusyFile.RunPatience); // one that stays can be written again
        return true;
    }

    /// <summary>Whether every file the backup lists can be read in the game (WI-5).</summary>
    public static bool CanReadAll(string path, BackupStore backup, Action<string>? log = null)
    {
        try
        {
            return GameIndex.ReadOnly(path, index =>
            {
                foreach (var file in backup.Entries.Keys)
                    if (index.TryGetFile(file, out var record))
                        record.Read();
                return true;
            });
        }
        catch (Exception e)
        {
            log?.Invoke($"cannot read the game: 0x{e.HResult:X8} {e.Message}");
            return false;
        }
    }

    internal static void Finish(FileStream game, long length, IReadOnlyList<(long At, Memory<byte> Bytes)> changes)
    {
        for (var i = 0; i < changes.Count; i++)
        {
            HeldStream.BeforeWrite?.Invoke(i);
            RandomAccess.Write(game.SafeFileHandle, changes[i].Bytes.Span, changes[i].At);
        }
        HeldStream.BeforeWrite?.Invoke(changes.Count);
        game.SetLength(length);
        game.Flush(flushToDisk: true);
        HeldStream.BeforeWrite?.Invoke(changes.Count + 1);
    }

    internal static void Write(string journal, string path, long length, IReadOnlyList<(long At, Memory<byte> Bytes)> changes, Reader old)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(journal)!);
        try
        {
            using var file = new FileStream(journal, FileMode.Create, FileAccess.Write, FileShare.None);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            void Put(ReadOnlySpan<byte> bytes)
            {
                hash.AppendData(bytes);
                file.Write(bytes);
            }
            Put(Magic);
            var name = Encoding.UTF8.GetBytes(Path.GetFullPath(path));
            Put(BitConverter.GetBytes(name.Length));
            Put(name);
            Put(BitConverter.GetBytes(length));
            Put(BitConverter.GetBytes(changes.Count));
            var before = new byte[HeldStream.PageSize];
            foreach (var (at, bytes) in changes)
            {
                Put(BitConverter.GetBytes(at));
                Put(BitConverter.GetBytes(bytes.Length));
                old(before.AsSpan(0, bytes.Length), at);
                for (var i = 0; i < bytes.Length; i += Sector)
                    Put(HashOf(before.AsSpan(i, Math.Min(Sector, bytes.Length - i))));
                Put(bytes.Span);
            }
            file.Write(hash.GetHashAndReset());
            file.Flush(flushToDisk: true);
        }
        catch
        {
            File.Delete(journal); // the game was not touched yet
            throw;
        }
    }

    private static byte[] HashOf(ReadOnlySpan<byte> sector) => SHA256.HashData(sector)[..HashSize];

    private static Run? Read(string journal, string path)
    {
        var data = File.ReadAllBytes(journal);
        if (data.Length < Magic.Length + 32 || !SHA256.HashData(data.AsSpan(0, data.Length - 32)).AsSpan().SequenceEqual(data.AsSpan(data.Length - 32))
            || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            return null;
        using var reader = new BinaryReader(new MemoryStream(data));
        reader.BaseStream.Position = Magic.Length;
        if (!Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32())).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            return null;
        var run = new Run(reader.ReadInt64(), [], []);
        for (var count = reader.ReadInt32(); count > 0; count--)
        {
            var at = reader.ReadInt64();
            var length = reader.ReadInt32();
            run.Old.Add(reader.ReadBytes((length + Sector - 1) / Sector * HashSize));
            run.Changes.Add((at, data.AsMemory((int)reader.BaseStream.Position, length)));
            reader.BaseStream.Position += length;
        }
        return run;
    }

    private sealed record Run(long Length, List<(long At, Memory<byte> Bytes)> Changes, List<byte[]> Old)
    {
        /// <summary>Whether every sector still has its bytes from before the run, or already those of after it.</summary>
        public bool Fits(FileStream game)
        {
            var now = new byte[HeldStream.PageSize];
            var end = game.Length;
            for (var c = 0; c < Changes.Count; c++)
            {
                var (at, bytes) = Changes[c];
                Array.Clear(now); // as when the hashes were made: past the end there are zeros
                RandomAccess.Read(game.SafeFileHandle, now.AsSpan(0, bytes.Length), at);
                for (var i = 0; i < bytes.Length; i += Sector)
                {
                    var sector = now.AsSpan(i, Math.Min(Sector, bytes.Length - i));
                    // The new bytes can be there while the file still has its old, shorter length.
                    var there = (int)Math.Clamp(end - at - i, 0, sector.Length);
                    if (!sector[..there].SequenceEqual(bytes.Span.Slice(i, there))
                        && !HashOf(sector).AsSpan().SequenceEqual(Old[c].AsSpan(i / Sector * HashSize, HashSize)))
                        return false;
                }
            }
            return true;
        }
    }
}
