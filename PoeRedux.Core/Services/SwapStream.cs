namespace PoeRedux.Services;

/// <summary>
/// _.index.bin, whose new version is written to a file beside it and takes its place in one step when it is flushed. Until then
/// the game has the old index, whole. The WI rules are in docs/product/requirements.md.
/// </summary>
internal sealed class SwapStream : Stream
{
    // A fixed name, so that the next run writes over what an unfinished one left (WI-7).
    internal const string NewSuffix = ".poeredux-new";

    private readonly string _path;
    private FileStream _file;
    private FileStream? _new;

    public SwapStream(string path)
    {
        // Replacing a link would leave the file it points to as it was.
        _path = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? Path.GetFullPath(path);
        _file = Open();
    }

    private string NewPath => _path + NewSuffix;
    private FileStream Current => _new ?? _file;

    /// <summary>Called right before the new index takes the place of the old one. Tests stop here.</summary>
    internal static Action? BeforeSwap { get; set; }

    private FileStream Open() => new(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

    // The library writes the whole index anew, so the new file starts empty.
    private FileStream New => _new ??= new FileStream(NewPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None) { Position = _file.Position };

    public override void Flush()
    {
        if (_new is null)
            return;
        try
        {
            _new.Flush(flushToDisk: true);
            _new.Dispose();
            BeforeSwap?.Invoke();
            _file.Dispose();
            try
            {
                File.Move(NewPath, _path, overwrite: true);
            }
            finally
            {
                _file = Open();
            }
            _new = null;
        }
        catch
        {
            DropNew(); // the old index is still there, whole (WI-8)
            throw;
        }
    }

    private void DropNew()
    {
        if (_new is null)
            return;
        _new.Dispose();
        _new = null;
        DeleteLeftover(_path);
    }

    /// <summary>Deletes a new index that never took its place.</summary>
    internal static void DeleteLeftover(string path)
    {
        try { File.Delete(path + NewSuffix); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next run writes over it
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DropNew(); // it was not flushed, so it is not whole
            _file.Dispose();
        }
        base.Dispose(disposing);
    }

    public override bool CanRead => _file.CanRead;
    public override bool CanSeek => _file.CanSeek;
    public override bool CanWrite => _file.CanWrite;
    public override long Length => Current.Length;
    public override long Position { get => Current.Position; set => Current.Position = value; }
    public override int Read(byte[] buffer, int offset, int count) => Current.Read(buffer, offset, count);
    public override int Read(Span<byte> buffer) => Current.Read(buffer);
    public override long Seek(long offset, SeekOrigin origin) => Current.Seek(offset, origin);
    public override void SetLength(long value) => New.SetLength(value);
    public override void Write(byte[] buffer, int offset, int count) => New.Write(buffer, offset, count);
    public override void Write(ReadOnlySpan<byte> buffer) => New.Write(buffer);
}

/// <summary>Bundles beside _.index.bin. A new one is on the drive, and not only in its cache, once it is closed (WI-2).</summary>
internal sealed class FlushedBundleFactory(string folder) : LibBundle3.DriveBundleFactory(folder)
{
    public override Stream CreateBundle(string bundlePath)
    {
        var path = BaseDirectory + bundlePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new FlushedFile(path);
    }

    private sealed class FlushedFile(string path) : FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read)
    {
        private bool _closed;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                _closed = true;
                Flush(flushToDisk: true);
            }
            base.Dispose(disposing);
        }
    }
}
