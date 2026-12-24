using System.Globalization;
using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>
/// When every original in the backup of one install was last good. The BC rules are in docs/product/window-additions.md.
/// It is a memory of the app in its settings: the backup itself stays as a version from before this knows it.
/// </summary>
public sealed class LastBackupCheck
{
    // Each archive that held the originals, with its size and the time it was written.
    private readonly Dictionary<string, string> _archives;

    private LastBackupCheck(string install, DateTime when, Dictionary<string, string> archives) => (Install, When, _archives) = (install, when, archives);

    /// <summary>The game file whose backup was checked.</summary>
    public string Install { get; }

    /// <summary>In UTC.</summary>
    public DateTime When { get; }

    /// <summary>
    /// What to remember if a check of <paramref name="store"/> that starts now finds every original good, or null when it
    /// cannot. Take it before the check, so that a change meanwhile does not count as checked.
    /// </summary>
    public static LastBackupCheck? Of(BackupStore store, string install, DateTime now) =>
        Stamps(store) is { Count: > 0 } archives ? new(Path.GetFullPath(install), now.ToUniversalTime(), archives) : null;

    /// <summary>
    /// Whether it still says something about the originals that <paramref name="store"/> needs now. Originals that an
    /// Apply added are in a new archive, which was not checked (BC-10).
    /// </summary>
    public bool Covers(BackupStore store) =>
        Stamps(store) is { Count: > 0 } now && now.All(a => _archives.TryGetValue(a.Key, out var stamp) && stamp == a.Value);

    // Null when an original is not there or has nothing to compare with: such a backup is never good (BC-9).
    private static Dictionary<string, string>? Stamps(BackupStore store)
    {
        var needed = store.Entries.Values.Where(e => e.IsPatched && !e.Created).ToList();
        if (needed.Any(e => e.Lost || e.Legacy || e.Rebuilt || store.IsOutOfReach(e)))
            return null;
        var stamps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var name in needed.Select(e => e.Archive).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (store.Archives.Find(a => Path.GetFileName(a).Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } path)
                    return null;
                var file = new FileInfo(path);
                stamps[name] = string.Create(CultureInfo.InvariantCulture, $"{file.Length} {file.LastWriteTimeUtc.Ticks}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        return stamps;
    }

    internal JsonObject ToJson()
    {
        var archives = new JsonObject();
        foreach (var (name, stamp) in _archives.OrderBy(a => a.Key, StringComparer.Ordinal))
            archives[name] = stamp;
        return new JsonObject { ["install"] = Install, ["when"] = When.ToString("O", CultureInfo.InvariantCulture), ["archives"] = archives };
    }

    /// <summary>The memory saved by <see cref="ToJson"/>, or null when it is missing or invalid (BC-11).</summary>
    internal static LastBackupCheck? FromJson(JsonNode? json)
    {
        if (json is not JsonObject o || !Read(o["install"], out var install) || install.Length == 0 || install.Contains('\0') || o["archives"] is not JsonObject saved
            || !Read(o["when"], out var text)
            || !DateTime.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when))
            return null;
        var archives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in saved)
        {
            if (Read(value, out var stamp))
                archives[name] = stamp;
        }
        return new LastBackupCheck(install, when, archives);

        static bool Read(JsonNode? node, out string value)
        {
            value = "";
            return node is JsonValue v && v.TryGetValue(out value!);
        }
    }
}
