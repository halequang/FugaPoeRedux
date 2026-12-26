using LibBundle3.Records;
using PoeRedux.Patches;
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace PoeRedux.Services;

/// <summary>
/// How often an effect that Effects keeps uses a particle file that Particles empties, with the built-in lists of both.
/// It decides what becomes of keep-parts. The CK rules are in docs/product/parts.
/// </summary>
/// <param name="Users">Kept packs and objects that name such a file themselves.</param>
/// <param name="Files">The particle files that they name.</param>
/// <param name="FilesWithParts">The same, with those named by the packs and objects that a kept one names, and so on.</param>
/// <param name="Swept">All files that Particles empties.</param>
/// <param name="Unknown">Names of files that are not in the game. Many of them mean that the names were read wrongly.</param>
/// <param name="Unchecked">Packs and objects left out, because they are patched and their originals are not known.</param>
/// <param name="Folders">For each kept entry of Effects, the folders of the files that its packs and objects name, with their number.</param>
public sealed partial record KeptParts(int Users, int Files, int FilesWithParts, int Swept, int Unknown, int Unchecked,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Folders)
{
    // A name is in quotes, or stands alone between spaces and signs.
    [GeneratedRegex("""(?:"(?<name>[^"\r\n]+?\.(?:pet|trl|epk|ao))"|(?<![^\s={(,;])(?<name>[^\s"={(,;]+\.(?:pet|trl|epk|ao))(?![^\s"}),;]))""",
        RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex FileName();

    /// <summary>The effect files that the text of a pack or object names, as the index writes their paths.</summary>
    internal static HashSet<string> Named(string text) =>
        FileName().Matches(text).Select(m => m.Groups["name"].Value.Replace('\\', '/').ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);

    /// <param name="original">The original bytes of a file that holds the given bytes now, or null when they are not known. Called from several threads.</param>
    internal static KeptParts Count(LibBundle3.Index index, FolderSweepPatch effects, FolderSweepPatch particles, Func<FileRecord, byte[], byte[]?> original)
    {
        var paths = index.Files.Values.Where(f => f.Path is not null).ToDictionary(f => f.Path!, StringComparer.Ordinal);
        bool Hides(string path) => particles.CanChange(path) && particles.ListedBy(path) is null;

        // First the kept packs and objects, then in each round those that the last ones name.
        var next = paths.Values.Where(f => effects.CanChange(f.Path!) && effects.ListedBy(f.Path!) is not null).ToList();
        var seen = next.Select(f => f.Path!).ToHashSet(StringComparer.Ordinal);
        var (users, notRead) = (0, 0);
        var (direct, all, unknown) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
        var byEntry = new SortedDictionary<string, HashSet<string>>(StringComparer.Ordinal);
        for (var first = true; next.Count > 0; first = false)
        {
            var found = new ConcurrentBag<(string User, HashSet<string> Names)>();
            var files = next;
            PatchRunner.ReadFiles(files, (i, current) =>
            {
                if (original(files[i], current) is { } bytes)
                    found.Add((files[i].Path!, Named(Encoding.Unicode.GetString(bytes))));
                else
                    Interlocked.Increment(ref notRead);
            });
            next = [];
            foreach (var (user, names) in found)
            {
                unknown.UnionWith(names.Where(n => !paths.ContainsKey(n)));
                var hidden = names.Where(n => paths.ContainsKey(n) && Hides(n)).ToList();
                all.UnionWith(hidden);
                if (first && hidden.Count > 0)
                {
                    users++;
                    direct.UnionWith(hidden);
                    var entry = effects.ListedBy(user)!;
                    if (!byEntry.TryGetValue(entry, out var used))
                        byEntry.Add(entry, used = new(StringComparer.Ordinal));
                    used.UnionWith(hidden);
                }
                // Packs and objects that Effects empties are followed too: keeping the whole effect would need them.
                next.AddRange(names.Where(n => effects.CanChange(n) && paths.ContainsKey(n) && seen.Add(n)).Select(n => paths[n]));
            }
        }
        return new(users, direct.Count, all.Count, paths.Keys.Count(Hides), unknown.Count, notRead, byEntry.ToDictionary(e => e.Key,
            e => (IReadOnlyDictionary<string, int>)e.Value.GroupBy(f => f[..f.LastIndexOf('/')]).OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal), StringComparer.Ordinal));
    }

    /// <summary>The numbers in one line, also to compare a later run with.</summary>
    public string Numbers => $"{Users:N0} kept effects use {Files:N0} particle files that Particles hides, of {Swept:N0}. With the effects that they use, {FilesWithParts:N0}";

    /// <summary>The kept entries, those with the most hidden files first, and up to <paramref name="folders"/> folders of each.</summary>
    public IEnumerable<string> Lines(int entries, int folders)
    {
        var sorted = Folders.OrderByDescending(e => e.Value.Values.Sum()).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();
        foreach (var (entry, used) in sorted.Take(entries))
        {
            yield return $"{entry}: {used.Values.Sum():N0}";
            foreach (var (folder, count) in used.Take(folders))
                yield return $"  {folder}: {count:N0}";
            if (used.Count > folders)
                yield return $"  and {used.Count - folders:N0} more";
        }
        if (sorted.Count > entries)
            yield return $"and {sorted.Count - entries:N0} more";
    }
}
