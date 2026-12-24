using LibBundle3.Nodes;
using LibBundle3.Records;
using PoeRedux.Data;
using PoeRedux.Helpers;

namespace PoeRedux.Patches;

/// <summary>
/// Returns the new content of a file, or <see langword="null"/> to leave it as it is.
/// Must not modify <paramref name="content"/>.
/// </summary>
public delegate byte[]? FileTransform(byte[] content);

/// <summary>
/// Files that the selected patches change, each with its transforms in patch order.
/// </summary>
public sealed class PatchPlan
{
    private readonly Dictionary<FileRecord, PlannedFile> _byRecord = [];
    private readonly List<PlannedFile> _files = [];

    public IReadOnlyList<PlannedFile> Files => _files;
    internal Dictionary<string, (HashSet<int> Owners, byte[] Content)> Objects { get; } = new(StringComparer.Ordinal);

    // Share table lookups between patches in this run only.
    private readonly Dictionary<FileRecord, Dictionary<string, int>> _idRows = [];

    internal IReadOnlyDictionary<string, int>? IdRows(DirectoryNode root, string path)
    {
        if (GameTree.FindFile(root, path) is not { } file)
            return null;
        if (_idRows.TryGetValue(file.Record, out var cached))
            return cached;
        try
        {
            var table = new Dat64(file.Record.Read().ToArray());
            var rows = new Dictionary<string, int>(table.RowCount, StringComparer.Ordinal);
            for (var row = 0; row < table.RowCount; row++)
                rows.TryAdd(table.String(row, 0), row);
            return _idRows[file.Record] = rows;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    internal const string ObjectPrefix = "metadata/poeredux/";
    internal const string UniqueSlotPrefix = "Metadata/PoeRedux/UniqueSlots/Slot";
    private static readonly string SlotPrefix = UniqueSlotPrefix.ToLowerInvariant();

    internal void AddObject(string type, byte[] content) => AddResource(type + ".ot", content);

    internal void AddResource(string name, byte[] content)
    {
        var path = name.ToLowerInvariant();
        if (!IsObjectPath(path) || path == Services.InstallMark.Path || content.Length == 0)
            throw new InvalidDataException("Invalid Redux object: " + name);
        if (Objects.TryGetValue(path, out var existing))
        {
            if (!existing.Content.AsSpan().SequenceEqual(content))
                throw new InvalidDataException("Conflicting Redux object definitions: " + name);
            existing.Owners.Add(Patch);
            return;
        }
        Objects.Add(path, ([Patch], content));
    }

    internal static bool IsObjectPath(string path)
    {
        if (path.StartsWith(SlotPrefix, StringComparison.Ordinal) && path.EndsWith(".ao", StringComparison.Ordinal))
            return path.Length > SlotPrefix.Length + 3 &&
                !path.AsSpan(SlotPrefix.Length, path.Length - SlotPrefix.Length - 3).ContainsAnyExceptInRange('0', '9');
        return path.StartsWith(ObjectPrefix, StringComparison.Ordinal) && path.EndsWith(".ot", StringComparison.Ordinal) &&
            path.Length > ObjectPrefix.Length + 3 && path[ObjectPrefix.Length..^3].All(char.IsAsciiLetterOrDigit);
    }

    /// <summary>The patch whose transforms <see cref="Add(FileRecord, FileTransform)"/> adds now, by its place in the run.</summary>
    public int Patch { get; set; }

    // Cross-file patches must plan against the same original that Apply will receive.
    internal Func<FileRecord, byte[]> ReadOriginal { get; init; } = file => file.Read().ToArray();

    public void Add(FileNode file, FileTransform transform) => Add(file.Record, transform);

    public void Add(FileRecord record, FileTransform transform) => For(record).Transforms.Add((transform, Patch));

    /// <summary>
    /// Notes in <paramref name="search"/> what <paramref name="namesIn"/> finds in the original of a file, when the run
    /// reads it anyway. Transforms cannot do this, as they must not change shared state.
    /// </summary>
    internal void Look(FileNode file, Func<byte[], IEnumerable<string>> namesIn, ChoiceSearch search) =>
        For(file.Record).Looks.Add((namesIn, search));

    private PlannedFile For(FileRecord record)
    {
        if (!_byRecord.TryGetValue(record, out var planned))
        {
            planned = new PlannedFile(record);
            _byRecord.Add(record, planned);
            _files.Add(planned);
        }
        return planned;
    }

    /// <summary>How many files each of <paramref name="patches"/> patches plans to change or add.</summary>
    internal int[] CountByPatch(int patches)
    {
        var counts = new int[patches];
        foreach (var patch in _files.SelectMany(f => f.Transforms.Select(t => t.Patch).Distinct()).Concat(Objects.Values.SelectMany(o => o.Owners.Distinct())))
            counts[patch]++;
        return counts;
    }

    /// <summary>Takes out everything that <paramref name="patch"/> planned, and leaves what others planned for the same files.</summary>
    internal void Drop(int patch)
    {
        foreach (var file in _files)
            file.Transforms.RemoveAll(t => t.Patch == patch);
        foreach (var file in _files.Where(f => f.Transforms.Count == 0))
            _byRecord.Remove(file.Record);
        _files.RemoveAll(f => f.Transforms.Count == 0);
        foreach (var (path, planned) in Objects)
        {
            // Removing during the loop is allowed for a Dictionary.
            if (planned.Owners.Remove(patch) && planned.Owners.Count == 0)
                Objects.Remove(path);
        }
    }
}

public sealed class PlannedFile(FileRecord record)
{
    public FileRecord Record { get; } = record;
    /// <summary>The transforms in order, each with the patch that added it.</summary>
    public List<(FileTransform Transform, int Patch)> Transforms { get; } = [];

    internal List<(Func<byte[], IEnumerable<string>> NamesIn, ChoiceSearch Search)> Looks { get; } = [];

    /// <summary>The patches that changed the content in the last <see cref="Apply"/>, in order. One thread works on a file.</summary>
    internal List<int> ChangedBy { get; } = [];

    /// <summary>
    /// Runs the transforms in order, each on the output of the previous one, and marks in <paramref name="changed"/>
    /// every patch whose transform changed the content. Runs on several threads at once: it only ever sets entries.
    /// </summary>
    /// <returns>The final content, or <see langword="null"/> if it is byte-for-byte the same as <paramref name="original"/>.</returns>
    public byte[]? Apply(byte[] original, bool[]? changed = null)
    {
        foreach (var (namesIn, search) in Looks)
        {
            foreach (var name in namesIn(original))
                search.Add(name);
        }
        var current = original;
        ChangedBy.Clear();
        foreach (var (transform, patch) in Transforms)
        {
            if (transform(current) is not { } result || result.AsSpan().SequenceEqual(current))
                continue;
            current = result;
            if (!ChangedBy.Contains(patch))
                ChangedBy.Add(patch);
            if (changed is not null)
                Volatile.Write(ref changed[patch], true);
        }
        return current.AsSpan().SequenceEqual(original) ? null : current;
    }
}
