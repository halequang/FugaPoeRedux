using LibBundle3.Nodes;
using LibBundle3.Records;
using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Patches;
using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>What one patch, or one switch of it by itself, would do to a game.</summary>
/// <param name="Id">The id of the patch, or patch/switch.</param>
/// <param name="Planned">Game files it wants to look at.</param>
/// <param name="Changed">Those it would change.</param>
/// <param name="Added">Files it would add.</param>
/// <param name="Unchecked">Files left out, because they are patched and their originals are not known.</param>
/// <param name="NothingChosen">Its options leave nothing to do, so changing nothing is right.</param>
/// <param name="Error">Why it could not run, or null.</param>
/// <param name="Notes">What it could not do as set.</param>
/// <param name="MissingParts">Parts of the whole patch that an Apply would report as finding nothing.</param>
public sealed record CheckedPatch(string Id, int Planned, int Changed, int Added, int Unchecked, bool NothingChosen, string? Error, IReadOnlyList<string> Notes,
    IReadOnlyList<string> MissingParts)
{
    public bool Failed => Error is not null || (Unchecked == 0 && !NothingChosen && (Changed + Added == 0 || MissingParts.Count > 0));
}

/// <param name="Game">The game the file is from.</param>
/// <param name="Patches">Each patch, followed by its switches.</param>
/// <param name="MissingFolders">Built-in kept folders that match no file of the game.</param>
/// <param name="Overlaps">For each two patches that change the same files, those files.</param>
/// <param name="Kept">Particles that the kept effects lose, or null without the two patches.</param>
public sealed record GameCheckReport(PoeGame Game, IReadOnlyList<CheckedPatch> Patches, IReadOnlyList<string> MissingFolders,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Overlaps, KeptParts? Kept = null)
{
    /// <summary>1 with an error, 2 when files could not be checked, otherwise 0.</summary>
    public int ExitCode => Patches.Any(p => p.Failed) ? 1 : Patches.Any(p => p.Unchecked > 0) ? 2 : 0;

    /// <summary>The numbers to compare a later run with. They hold no path of the PC.</summary>
    public JsonObject ToJson() => new()
    {
        ["patches"] = new JsonObject(Patches.Select(p => KeyValuePair.Create(p.Id, (JsonNode?)Numbers(p)))),
        ["missingFolders"] = new JsonArray([.. MissingFolders.Select(f => (JsonNode?)f)]),
        ["overlaps"] = new JsonObject(Overlaps.Select(o => KeyValuePair.Create(o.Key, (JsonNode?)Count(o.Value.Count, "file")))),
        ["keptParts"] = Kept?.Numbers,
    };

    /// <summary>The report as text. With <paramref name="saved"/>, from <see cref="ToJson"/>, it also says what changed since then.</summary>
    public IEnumerable<string> Lines(JsonObject? saved = null)
    {
        const int maxFiles = 10;
        foreach (var p in Patches)
        {
            var state = p.Failed ? "FAIL" : p.Unchecked > 0 ? "??  " : "ok  ";
            yield return $"{state} {(p.Id.Contains('/') ? "  " : "")}{p.Id}: {p.Error ?? (p.NothingChosen ? "nothing chosen" : Numbers(p))}";
            foreach (var note in p.Notes)
                yield return "         " + note;
            if (p.MissingParts.Count > 0)
                yield return "         found nothing: " + string.Join(", ", p.MissingParts);
        }

        yield return "";
        yield return $"Built-in folders that are not in the game: {MissingFolders.Count}";
        var known = (saved?["missingFolders"] as JsonArray)?.Select(f => f?.ToString()).ToHashSet();
        foreach (var folder in MissingFolders)
            yield return $"  {folder}{(known?.Contains(folder) == false ? "  (new)" : "")}";

        yield return "";
        yield return $"Two patches that change the same files: {Overlaps.Count}";
        foreach (var (pair, files) in Overlaps)
        {
            yield return $"  {pair}: {Count(files.Count, "file")}";
            foreach (var file in files.Take(maxFiles))
                yield return "    " + file;
            if (files.Count > maxFiles)
                yield return $"    and {files.Count - maxFiles:N0} more";
        }

        if (Kept is not null)
        {
            yield return "";
            yield return Kept.Numbers + ".";
            if (Kept.Unknown > 0)
                yield return $"  They also name {Count(Kept.Unknown, "file")} that the game does not have.";
            if (Kept.Unchecked > 0)
                yield return $"  {Count(Kept.Unchecked, "effect")} not read: patched, and the originals are not in a backup here.";
            foreach (var line in Kept.Lines(maxFiles, 3))
                yield return "  " + line;
        }

        if (saved is not null)
        {
            var changes = Changes(saved).ToList();
            yield return "";
            yield return changes.Count == 0 ? "Nothing changed since the saved run." : "Changed since the saved run:";
            foreach (var change in changes)
                yield return "  " + change;
        }

        yield return "";
        var failed = Patches.Count(p => p.Failed);
        var left = Patches.Count(p => !p.Failed && p.Unchecked > 0);
        if (failed > 0)
            yield return $"{failed} of {Patches.Count} checks failed.";
        if (left > 0)
            yield return $"{left} of {Patches.Count} could not be checked in full: their files are patched, and the originals are not in a backup here.";
        if (failed + left == 0)
            yield return "All checks passed.";
    }

    private IEnumerable<string> Changes(JsonObject saved)
    {
        var now = ToJson();
        foreach (var part in new[] { "patches", "overlaps" })
        {
            var (before, after) = (saved[part] as JsonObject ?? [], now[part]!.AsObject());
            foreach (var key in after.Select(p => p.Key).Union(before.Select(p => p.Key)))
            {
                var (old, current) = (before[key]?.ToString() ?? "none", after[key]?.ToString() ?? "none");
                if (old != current)
                    yield return $"{key}: {old} -> {current}";
            }
        }
        // Not in numbers that were saved before this was counted.
        if (saved["keptParts"]?.ToString() is { } keptBefore && keptBefore != Kept?.Numbers)
            yield return $"kept effects: {keptBefore} -> {Kept?.Numbers ?? "none"}";
        foreach (var folder in (saved["missingFolders"] as JsonArray ?? []).Select(f => f?.ToString()).OfType<string>().Except(MissingFolders))
            yield return $"{folder}: in the game again, or not built in any more";
    }

    private static string Numbers(CheckedPatch p) =>
        $"{Count(p.Planned, "file")} planned, {p.Changed:N0} would change"
        + (p.Added > 0 ? $", {p.Added:N0} added" : "")
        + (p.Unchecked > 0 ? $", {p.Unchecked:N0} not checked" : "");

    private static string Count(int count, string what) => $"{count:N0} {what}{(count == 1 ? "" : "s")}";
}

/// <summary>
/// Runs every patch on a real game without writing anything, so that one that a game update broke is found before a release.
/// Used by scripts/game-check.cs. The GK rules are in docs/product/parts.
/// </summary>
public static class GameCheck
{
    private sealed record Check(string Id, IPatch Patch, bool Whole, string? Error, IReadOnlyList<string> Notes);

    private sealed class NoOriginalException : Exception;

    /// <param name="create">The patches to check, new ones with each call. The catalog of the game when null.</param>
    /// <exception cref="InvalidDataException">The file does not tell which game it is from.</exception>
    public static GameCheckReport Run(string path, Func<PoeGame, List<IPatch>>? create = null)
    {
        create ??= PatchCatalog.Create;
        var game = GameIndex.ReadOnly(path, GameIndex.GameOf)
            ?? throw new InvalidDataException("This file does not tell if it is from PoE 1 or PoE 2.");
        var checks = Checks(path, () => create(game));
        return GameIndex.ReadOnly(path, index => Run(index, path, game, checks));
    }

    // Each check gets a patch of its own: transforms read the options when they run, after all patches were collected.
    private static List<Check> Checks(string path, Func<List<IPatch>> create)
    {
        var checks = new List<Check>();
        var patches = create();
        for (var i = 0; i < patches.Count; i++)
        {
            var patch = patches[i];
            var notes = new List<string>();
            checks.Add(new(patch.Id, patch, true, patch is UniqueItems uniques ? SelectAll(uniques, path, notes) : null, notes));
            if (patch is not SwitchPatch { Switches: var switches })
                continue;
            foreach (var one in switches)
            {
                var alone = (SwitchPatch)create()[i];
                alone.Off.UnionWith(switches.Select(s => s.Id));
                alone.Off.Remove(one.Id);
                checks.Add(new($"{patch.Id}/{one.Id}", alone, false, null, []));
            }
        }
        return checks;
    }

    // Nothing is selected by default. With every unique selected, one that cannot be marked is found too.
    private static string? SelectAll(UniqueItems patch, string path, List<string> notes)
    {
        try
        {
            var catalog = patch.ReadCatalog(path);
            patch.Selected.UnionWith(catalog.Items.Select(i => i.Name));
            if (catalog.WithoutModel.Count > 0)
                notes.Add("left out, because their model is not in the game: " + string.Join(", ", catalog.WithoutModel));
            return patch.NothingChosen ? "The game has no unique that can be marked." : null;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return e.Message;
        }
    }

    private static GameCheckReport Run(LibBundle3.Index index, string path, PoeGame game, List<Check> checks)
    {
        index.ParsePaths();
        var root = index.BuildTree(true);
        var originals = new Originals(index, BackupStore.Peek(game, path, index));
        var errors = checks.Select(c => c.Error).ToArray();
        var (planned, changed, added, skipped) = (new int[checks.Count], new int[checks.Count], new int[checks.Count], new int[checks.Count]);
        var files = new Dictionary<FileRecord, List<(int Check, PlannedFile File)>>();
        var overlaps = new ConcurrentBag<(string Pair, string Path)>();
        KeptParts? kept = null;
        try
        {
            for (var i = 0; i < checks.Count; i++)
            {
                if (errors[i] is not null)
                    continue;
                // A plan each: the same added file may differ between a patch and one of its switches.
                var plan = new PatchPlan
                {
                    ReadOriginal = file => originals.Of(file, file.Read().ToArray()) ?? throw new NoOriginalException(),
                };
                try
                {
                    checks[i].Patch.Collect(root, plan);
                }
                catch (NoOriginalException)
                {
                    skipped[i] = 1; // the plan is not complete, so its numbers would mislead
                    continue;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    errors[i] = e.Message;
                    continue;
                }
                planned[i] = plan.Files.Count;
                added[i] = plan.Objects.Count;
                foreach (var file in plan.Files)
                {
                    if (!files.TryGetValue(file.Record, out var users))
                        files.Add(file.Record, users = []);
                    users.Add((i, file));
                }
            }

            var records = files.Keys.ToList();
            PatchRunner.ReadFiles(records, (r, current) =>
            {
                var users = files[records[r]];
                if (originals.Of(records[r], current) is not { } original)
                {
                    users.ForEach(u => Interlocked.Increment(ref skipped[u.Check]));
                    return;
                }
                var patches = new List<string>();
                foreach (var (check, file) in users)
                {
                    try
                    {
                        if (file.Apply(original) is null)
                            continue;
                    }
                    catch (Exception e) when (e is not OutOfMemoryException)
                    {
                        Interlocked.CompareExchange(ref errors[check], $"{records[r].Path}: {e.Message}", null);
                        continue;
                    }
                    Interlocked.Increment(ref changed[check]);
                    if (checks[check].Whole)
                        patches.Add(checks[check].Id);
                }
                for (var a = 0; a < patches.Count; a++)
                    for (var b = a + 1; b < patches.Count; b++)
                        overlaps.Add(($"{patches[a]} + {patches[b]}", records[r].Path));
            });
            if (checks.Find(c => c.Patch is Effects)?.Patch is Effects effects && checks.Find(c => c.Patch is Particles)?.Patch is Particles particles)
                kept = KeptParts.Count(index, effects, particles, originals.Of);
        }
        finally
        {
            originals.Close();
        }

        return new GameCheckReport(game,
            checks.Select((c, i) => new CheckedPatch(c.Id, planned[i], changed[i], added[i], skipped[i], c.Patch.NothingChosen, errors[i],
                c.Patch is MonsterIcons icons ? [.. c.Notes, .. icons.Notes] : c.Notes,
                c.Whole && errors[i] is null && c.Patch is IPatchParts { Parts: var parts } ? parts.Missing : [])).ToList(),
            checks.Where(c => c.Whole).Select(c => c.Patch).OfType<FolderSweepPatch>().SelectMany(p => p.DefaultKept.Concat(p.SafeKept))
                .Distinct(StringComparer.Ordinal).Where(f => !IsInGame(root, f)).Order(StringComparer.Ordinal).ToList(),
            new SortedDictionary<string, IReadOnlyList<string>>(overlaps.GroupBy(o => o.Pair, o => o.Path)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Order(StringComparer.Ordinal).ToList()), StringComparer.Ordinal), kept);
    }

    // As FolderSweepPatch matches: by the start of the path.
    private static bool IsInGame(DirectoryNode root, string prefix)
    {
        var slash = prefix.LastIndexOf('/');
        return GameTree.FindDirectory(root, prefix[..slash]) is { } dir
            && dir.Children.Any(n => n.Name.StartsWith(prefix[(slash + 1)..], StringComparison.Ordinal));
    }

    /// <summary>Tells the original bytes of files, by the same signs as <see cref="PatchRunner"/>, and never by a guess.</summary>
    private sealed class Originals(LibBundle3.Index index, BackupStore? store)
    {
        // Originals that a restore put back stay in PoE Redux's bundles, without an entry. Only the mark tells them from patched files.
        private readonly bool _restoredAreKnown = InstallMark.Read(index) is { } mark
            ? mark.Backup is null || (store is not null && (store.Id is null || store.Id == mark.Backup))
            : store is not null;

        /// <summary>The original of a file that holds <paramref name="current"/> now, or null when it is not known. Thread-safe.</summary>
        public byte[]? Of(FileRecord file, byte[] current)
        {
            if (store?.Find(file.Path) is not { } entry)
                return _restoredAreKnown || !PatchIndex.IsPatchedFile(file) ? current : null;
            var hash = BackupStore.Hash(current);
            if (entry.Original == hash)
                return current;
            if (entry.Lost)
                return PatchIndex.IsPatchedFile(file) ? null : current;
            // Without hashes nothing tells if the file is patched, or if its stored original is of this game version.
            if (entry.Legacy && entry.Written.Count == 0)
                return null;
            if (!entry.Wrote(hash))
                return PatchIndex.IsReduxFile(file) ? null : current; // damaged, or replaced by the game
            try { return store.ReadOriginal(file.Path); }
            catch (DamagedOriginalException) { return null; }
        }

        public void Close() => store?.CloseArchives();
    }
}
