using PoeRedux.Helpers;
using System.Buffers.Binary;
using System.Text;

namespace PoeRedux.Services;

/// <summary>
/// Content.ggpk, opened so that a run changes all of it or nothing. Bytes that the game does not use yet, in free records and
/// past the end, are written at once. All other changes wait in memory until <see cref="Commit"/>: it writes them to a journal
/// in the backup folder first, so that <see cref="UnfinishedRun.Repair"/> can finish them after a power cut. The old index
/// alone would not be enough for that: a run also changes folder records, the list of free records and the header.
/// </summary>
internal sealed class HeldStream(string path) : Stream
{
    internal const int PageSize = 4096;

    private readonly FileStream _file = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1, FileOptions.RandomAccess);
    private readonly SortedDictionary<long, byte[]> _held = [];
    private List<(long First, long End)>? _free; // whole pages that lie in free records, as at the last commit
    private long _committed = new FileInfo(path).Length;
    private long _length = new FileInfo(path).Length;
    private long _position;
    private bool _closed, _halfWritten;

    /// <summary>Called before each write of a commit to Content.ggpk, with its number. Tests stop here.</summary>
    internal static Action<int>? BeforeWrite { get; set; }

    public override bool CanRead => !_closed;
    public override bool CanSeek => !_closed;
    public override bool CanWrite => !_closed;
    public override long Length => _length;
    public override long Position { get => _position; set => _position = value; }

    public override long Seek(long offset, SeekOrigin origin) => _position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _position + offset,
        _ => _length + offset,
    };

    // Shorter only at the commit: what is cut off belongs to the old index.
    public override void SetLength(long value) => _length = value;

    public override void Flush() { } // nothing reaches the game's files before Commit

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var total = (int)Math.Min(buffer.Length, Math.Max(0, _length - _position));
        for (var done = 0; done < total;)
        {
            var at = _position + done;
            var into = (int)(at % PageSize);
            if (_held.TryGetValue(at / PageSize, out var page))
            {
                var part = Math.Min(total - done, PageSize - into);
                page.AsSpan(into, part).CopyTo(buffer[done..]);
                done += part;
                continue;
            }
            // As many pages at once as nothing holds.
            var length = Math.Min(total - done, PageSize - into);
            while (done + length < total && !_held.ContainsKey((at + length) / PageSize))
                length = Math.Min(total - done, length + PageSize);
            ReadFile(buffer.Slice(done, length), at);
            done += length;
        }
        _position += total;
        return total;
    }

    // Past the end of the file there are zeros, as in a file that was made longer.
    private void ReadFile(Span<byte> buffer, long at)
    {
        while (buffer.Length > 0)
        {
            var read = RandomAccess.Read(_file.SafeFileHandle, buffer, at);
            if (read == 0)
            {
                buffer.Clear();
                return;
            }
            buffer = buffer[read..];
            at += read;
        }
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (buffer.Length > 0)
        {
            var into = (int)(_position % PageSize);
            var part = Math.Min(buffer.Length, PageSize - into);
            if (IsUnused(_position / PageSize))
            {
                while (part < buffer.Length && IsUnused((_position + part) / PageSize))
                    part = Math.Min(buffer.Length, part + PageSize);
                RandomAccess.Write(_file.SafeFileHandle, buffer[..part], _position);
            }
            else
            {
                var number = _position / PageSize;
                if (!_held.TryGetValue(number, out var page))
                {
                    page = new byte[PageSize];
                    ReadFile(page, number * PageSize);
                    _held.Add(number, page);
                }
                buffer[..part].CopyTo(page.AsSpan(into));
            }
            buffer = buffer[part..];
            _position += part;
            _length = Math.Max(_length, _position);
        }
    }

    /// <summary>Whether the game, as it was at the last commit, uses no byte of the page.</summary>
    private bool IsUnused(long page)
    {
        if (page * PageSize >= _committed)
            return true;
        _free ??= FreePages();
        int low = 0, high = _free.Count - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (page < _free[middle].First)
                high = middle - 1;
            else if (page >= _free[middle].End)
                low = middle + 1;
            else
                return true;
        }
        return false;
    }

    // The header holds the offset of the first free record, and each of them the offset of the next.
    private List<(long, long)> FreePages()
    {
        var pages = new List<(long First, long End)>();
        var seen = new HashSet<long>();
        Span<byte> head = stackalloc byte[28];
        ReadFile(head, 0);
        for (var at = BinaryPrimitives.ReadInt64LittleEndian(head[20..]); at > 0 && at < _committed && seen.Add(at);)
        {
            ReadFile(head[..16], at);
            if (!head.Slice(4, 4).SequenceEqual("FREE"u8))
                break;
            // Its own first 16 bytes are part of the list.
            var first = (at + 16 + PageSize - 1) / PageSize;
            var end = Math.Min(at + BinaryPrimitives.ReadUInt32LittleEndian(head), _committed) / PageSize;
            if (end > first)
                pages.Add((first, end));
            at = BinaryPrimitives.ReadInt64LittleEndian(head[8..]);
        }
        pages.Sort();
        return pages;
    }

    /// <summary>Makes all changes part of the game's file.</summary>
    public void Commit()
    {
        if (_held.Count == 0 && _length == _committed)
            return;
        _file.Flush(flushToDisk: true); // the bundles, before anything points to them (WI-2)
        var changes = _held.Where(p => p.Key * PageSize < _length)
            .Select(p => (At: p.Key * PageSize, Bytes: p.Value.AsMemory(0, (int)Math.Min(PageSize, _length - p.Key * PageSize)))).ToList();
        var journal = UnfinishedRun.JournalOf(path);
        UnfinishedRun.Write(journal, path, _length, changes, ReadFile);
        _halfWritten = true;
        UnfinishedRun.Finish(_file, _length, changes);
        // The game is whole from here on, so nothing below may fail: Dispose would cut off what lies past the old end.
        _halfWritten = false;
        _held.Clear();
        _free = null;
        _committed = _length;
        // One that stays, because another program holds it, only makes the window offer a repair that changes nothing.
        BusyFile.TryDelete(journal, BusyFile.RunPatience);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            // Bundles of a run that did not finish. Nothing points to them.
            if (!_halfWritten && _file.Length > _committed)
                _file.SetLength(_committed);
            _file.Dispose();
        }
        base.Dispose(disposing);
    }
}
