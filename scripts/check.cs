#:project ../PoeRedux.Core/PoeRedux.Core.csproj
#:property PublishAot=false

// Harness check: dotnet run scripts/check.cs
// Runs the real patch catalog, settings and backup code without a game install, and checks that
// docs/features, the README and the UI tables agree with the catalog. Exit code 1 on any failure.

using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, ".."));
var failures = 0;
AppFolder.StayOut(Path.Combine(Path.GetTempPath(), "poeredux-check-unused"));

var catalogs = Enum.GetValues<PoeGame>().ToDictionary(g => g, g => PatchCatalog.Create(g));

Check("patch ids are unique in each game", () =>
    catalogs.SelectMany(c => c.Value.GroupBy(p => p.Id).Where(g => g.Count() > 1).Select(g => $"{c.Key}: {g.Key}")));

Check("default settings save as null", () =>
    from c in catalogs
    from p in c.Value.OfType<IPatchSettings>()
    where ResetAndSave(p) is not null
    select $"{c.Key}: {((IPatch)p).Id}");

Check("changed settings survive a save and load", SettingsRoundTrip);
Check("invalid settings are ignored", InvalidSettings);
Check("settings file round trip", SettingsFile);
Check("backup store keeps originals and discards uncommitted ones", Backups);
Check("docs/features matches the catalog", FeatureList);
Check("every rule number is given once", RuleNumbers);
Check("every unreleased change is one line in docs/changes", Changes);
Check("README, PatchNotes and column table cover every patch", Tables);
Check("play-check.md has every patch once", PlayCheck);
Check("README promises no speed that nobody measured", SpeedCheck);

Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} check(s) failed.");
return failures == 0 ? 0 : 1;

void Check(string name, Func<IEnumerable<string>> run)
{
    List<string> problems;
    try { problems = run().ToList(); }
    catch (Exception e) { problems = [e.ToString()]; }
    Console.WriteLine($"{(problems.Count == 0 ? "ok  " : "FAIL")} {name}");
    foreach (var problem in problems)
        Console.WriteLine("       " + problem);
    if (problems.Count > 0)
        failures++;
}

static string SourcePath([CallerFilePath] string path = "") => path;

static JsonObject? ResetAndSave(IPatchSettings patch)
{
    patch.ResetSettings();
    return patch.SaveSettings();
}

static IEnumerable<string> SettingsRoundTrip()
{
    var samples = new Dictionary<string, string>
    {
        ["camera"] = """{"zoom":3.1}""",
        ["minimap"] = """{"edgeOpacity":0.35}""",
        ["environment"] = """{"off":["fog"]}""",
        ["unique-items"] = """{"items":["Mageblood"]}""",
        ["effects"] = """{"keep":["metadata/harness_check"]}""",
        ["particles"] = """{"choice":"safe","keep":["metadata/effects/spells/monsters_effects","metadata/monsters/monstermods","metadata/particles/monster_effects"]}""",
        ["mtx"] = """{"keep":["metadata/effects/microtransactions/harness_check"]}""",
    };
    foreach (var game in Enum.GetValues<PoeGame>())
    foreach (var (id, json) in samples)
    {
        var expected = JsonNode.Parse(json)!.AsObject();
        var patch = (IPatchSettings)PatchCatalog.Create(game).Single(p => p.Id == id);
        patch.LoadSettings(expected.DeepClone().AsObject());
        var saved = patch.SaveSettings();
        if (!JsonNode.DeepEquals(saved, expected))
            yield return $"{game} {id}: loaded {json}, saved {saved?.ToJsonString() ?? "null"}";
    }
}

static IEnumerable<string> InvalidSettings()
{
    // Wrong types under the keys the patches read. LoadSettings must fall back to defaults, not throw.
    const string bad = """{"zoom":"x","edgeOpacity":"x","edgeColor":5,"off":[1,"nope"],"on":"x","keep":[3],"items":[4],"icon":7,"groups":[],"lines":[]}""";
    foreach (var game in Enum.GetValues<PoeGame>())
    foreach (var patch in PatchCatalog.Create(game).OfType<IPatchSettings>())
    {
        string? problem = null;
        try
        {
            patch.LoadSettings(JsonNode.Parse(bad)!.AsObject());
            if (patch.SaveSettings() is { } saved)
                problem = "kept " + saved.ToJsonString();
        }
        catch (Exception e) { problem = e.GetType().Name + ": " + e.Message; }
        if (problem is not null)
            yield return $"{game} {((IPatch)patch).Id}: {problem}";
    }
}

static IEnumerable<string> SettingsFile()
{
    var dir = Directory.CreateTempSubdirectory("poeredux-check-");
    try
    {
        AppSettings.FilePath = Path.Combine(dir.FullName, "settings.json");
        var settings = new AppSettings { Game = PoeGame.PoE2 };
        settings.For(PoeGame.PoE2).Path = "game/_.index.bin";
        settings.For(PoeGame.PoE2).Selected = ["camera", "minimap"];
        settings.For(PoeGame.PoE2).PatchSettings["camera"] = new JsonObject { ["zoom"] = 3.1 };
        settings.Save();
        var loaded = AppSettings.Load();
        var game = loaded.For(PoeGame.PoE2);
        if (loaded.Game != PoeGame.PoE2) yield return "game was not kept";
        if (game.Path != "game/_.index.bin") yield return "path was not kept";
        if (game.Selected?.SetEquals(["camera", "minimap"]) != true) yield return "selection was not kept";
        if ((double?)game.PatchSettings.GetValueOrDefault("camera")?["zoom"] != 3.1) yield return "patch options were not kept";
        if (loaded.For(PoeGame.PoE1).Selected is not null) yield return "an untouched game gained a selection";
    }
    finally { dir.Delete(true); }
}

static IEnumerable<string> Backups()
{
    var dir = Directory.CreateTempSubdirectory("poeredux-check-");
    try
    {
        BackupStore.BackupDirectory = dir.FullName;
        const string path = "metadata/a.ot", install = "game/_.index.bin";
        byte[] original = [1, 2, 3], patched = [4, 5, 6];
        var stranger = Path.Combine(dir.FullName, "keep-me.txt");
        File.WriteAllText(stranger, "not a backup");

        using (var abandoned = BackupStore.Open(PoeGame.PoE1, install).BeginSession())
            abandoned.Add(path, original);
        if (BackupStore.Find(PoeGame.PoE1, install) is not null) yield return "an uncommitted session left an archive";

        var store = BackupStore.Open(PoeGame.PoE1, install);
        using (var session = store.BeginSession())
        {
            session.Add(path, original);
            session.Commit();
            store.AddArchive(session.ArchivePath);
            store.RecordWrite(path, new BackupEntry { Archive = session.ArchiveName, Original = BackupStore.Hash(original) }, BackupStore.Hash(patched));
            store.Save();
        }

        var reopened = BackupStore.Open(PoeGame.PoE1, install);
        if (reopened.PatchedCount != 1) yield return $"expected 1 patched file, found {reopened.PatchedCount}";
        if (reopened.Find(path)?.Wrote(BackupStore.Hash(patched)) != true) yield return "the written hash was not kept";
        if (!reopened.ReadOriginal(path).AsSpan().SequenceEqual(original)) yield return "the original bytes changed";
        reopened.CloseArchives();
        if (BackupStore.Find(PoeGame.PoE2, install) is not null) yield return "a PoE 1 backup shows up for PoE 2";

        reopened.Delete();
        if (BackupStore.Find(PoeGame.PoE1, install) is not null) yield return "Delete left an archive";
        if (!File.Exists(stranger)) yield return "Delete removed a file that is not a backup";
    }
    finally { dir.Delete(true); }
}

// Every feature has its own file, docs/features/<id>.json, so that two branches do not meet in one.
IReadOnlyList<(string Id, JsonObject Fields)> Features() =>
    Directory.GetFiles(Path.Combine(root, "docs/features"), "*.json").Order(StringComparer.Ordinal)
        .Select(f => (Path.GetFileNameWithoutExtension(f), JsonNode.Parse(File.ReadAllText(f))!.AsObject())).ToList();

IEnumerable<string> FeatureList()
{
    // The table in the README there: | `planned` | what it means |
    var statuses = Regex.Matches(File.ReadAllText(Path.Combine(root, "docs/features/README.md")), @"^\| `([a-z_]+)` \|", RegexOptions.Multiline)
        .Select(m => m.Groups[1].Value).ToHashSet();
    var features = Features();

    if (features.Count(f => (string)f.Fields["status"]! == "in_progress") > 1)
        yield return "more than one feature is in_progress";

    foreach (var (id, f) in features)
    {
        if (f.ContainsKey("id"))
            yield return $"{id}: the name of the file is the id, so leave the field out";
        var status = (string)f["status"]!;
        if (!statuses.Contains(status))
            yield return $"{id}: unknown status {status}";
        if (status == "passing" && string.IsNullOrWhiteSpace((string?)f["evidence"]))
            yield return $"{id}: passing without evidence";
        // Also after a feature is built: its section holds the rules that the tests name. Only the oldest features have none.
        if ((string?)f["spec"] is not { } spec)
        {
            if (status == "planned")
                yield return $"{id}: planned without a spec";
        }
        else if (!File.Exists(Path.Combine(root, spec)))
            yield return $"{id}: its spec {spec} does not exist";
        else if (!File.ReadLines(Path.Combine(root, spec)).Any(l => l.StartsWith($"### `{id}`", StringComparison.Ordinal)))
            yield return $"{id}: {spec} has no section \"### `{id}`\"";
        foreach (var file in f["files"]!.AsArray().Select(n => (string)n!))
            if (!Path.Exists(Path.Combine(root, file)))
                yield return $"{id}: no such file {file}";
    }

    var listed = features.Where(f => (string)f.Fields["area"]! == "patch" && (string)f.Fields["status"]! != "planned").ToDictionary(
        f => f.Id, f => f.Fields["games"]!.AsArray().Select(g => (string)g!).ToHashSet());
    foreach (var (game, patches) in catalogs)
    {
        var ids = patches.Select(p => p.Id).ToHashSet();
        foreach (var id in ids.Where(id => !listed.TryGetValue(id, out var games) || !games.Contains(game.ToString())))
            yield return $"{id}: offered for {game}, missing from the list";
        foreach (var id in listed.Where(l => l.Value.Contains(game.ToString()) && !ids.Contains(l.Key)).Select(l => l.Key))
            yield return $"{id}: listed for {game}, not in the catalog";
    }
}

// SF-5: tests name a rule by its number alone. A second feature may go on with the numbers of a code, but not repeat one.
IEnumerable<string> RuleNumbers() =>
    from file in Directory.GetFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories)
    from line in File.ReadLines(file)
    let rule = Regex.Match(line, @"^\s*- \*\*([A-Z]{2}-[0-9]+)\*\*")
    where rule.Success
    group Path.GetRelativePath(root, file).Replace('\\', '/') by rule.Groups[1].Value into places
    where places.Count() > 1
    select $"{places.Key} is given {places.Count()} times: {string.Join(", ", places)}";

// SF-3: scripts/release.cs puts these together for a release.
IEnumerable<string> Changes()
{
    var folder = Path.Combine(root, "docs/changes");
    if (!File.Exists(Path.Combine(folder, "README.md"))) yield return "docs/changes/README.md is gone; without it the folder goes too";
    foreach (var file in Directory.GetFiles(folder).Where(f => Path.GetFileName(f) != "README.md"))
    {
        if (!Regex.IsMatch(Path.GetFileName(file), @"\A[0-9]{3}-[a-z0-9-]+\.md\z")) yield return $"docs/changes/{Path.GetFileName(file)}: name it like 350-short-title.md";
        if (!Regex.IsMatch(File.ReadAllText(file).Trim(), @"\A- \*\*[^*\n]+\*\*: [^\r\n]+\z")) yield return $"docs/changes/{Path.GetFileName(file)} is not one line like \"- **Title**: What is new.\"";
    }
    if (File.ReadLines(Path.Combine(root, "CHANGELOG.md")).Any(l => l.StartsWith("## Unreleased", StringComparison.Ordinal))) yield return "CHANGELOG.md has a section Unreleased; its lines belong into docs/changes";
}

// Tables of patches start with "| Patch", and the looks that a planned feature waits for with "| For".
IEnumerable<string> PlayCheck()
{
    const string file = "docs/harness/play-check.md";
    var patches = catalogs.Values.SelectMany(p => p).Select(p => p.Id).ToHashSet();
    var features = Features().Select(f => f.Id).ToHashSet();
    var seen = new List<string>();
    var known = patches;
    foreach (var line in File.ReadLines(Path.Combine(root, file)))
    {
        if (line.StartsWith("| Patch ", StringComparison.Ordinal)) known = patches;
        if (line.StartsWith("| For ", StringComparison.Ordinal)) known = features;
        if (Regex.Match(line, @"^\| `([^`]+)` \|") is not { Success: true } row)
            continue;
        var id = row.Groups[1].Value;
        if (!known.Contains(id)) yield return $"{file}: there is no {(known == patches ? "patch" : "feature")} {id}";
        if (known == patches) seen.Add(id);
    }
    foreach (var id in patches.Except(seen)) yield return $"{file} has no line for {id}";
    foreach (var id in seen.GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key)) yield return $"{file} has {id} twice";
}

// MS-5: README.md may name a gain only after a session has put results into speed-check.md. PlainNotesTests looks at the patch texts.
IEnumerable<string> SpeedCheck()
{
    if (!File.ReadAllText(Path.Combine(root, "docs/harness/speed-check.md")).Contains("Nothing measured yet.", StringComparison.Ordinal)) yield break;
    foreach (var line in File.ReadLines(Path.Combine(root, "README.md")))
        if (Regex.Match(line, @"\b(faster|smoother|fps|frame ?rate|frames per second|performance)\b", RegexOptions.IgnoreCase) is { Success: true } word)
            yield return $"README.md says \"{word.Value}\", and docs/harness/speed-check.md has no result";
}

IEnumerable<string> Tables()
{
    var builtIn = catalogs.Values.SelectMany(p => p).OfType<FolderSweepPatch>().SelectMany(p => p.DefaultKept.Concat(p.SafeKept)).ToHashSet();
    foreach (var folder in FolderNames.Folders.Where(f => !builtIn.Contains(f))) yield return $"FolderNames.cs names {folder}, which is in no built-in list";
    foreach (var folder in builtIn.Where(f => !FolderNames.Folders.Contains(f))) yield return $"FolderNames.cs has no group for {folder}";
    var readme = File.ReadAllText(Path.Combine(root, "README.md"));
    // The menu of the app links to this heading.
    if (!Regex.IsMatch(readme, @"^## Questions\r?$", RegexOptions.Multiline)) yield return "README.md has no section Questions";
    var notes = File.ReadAllText(Path.Combine(root, "PoeRedux.Shell/ViewModels/PatchNotes.cs"));
    var columns = File.ReadAllText(Path.Combine(root, "PoeRedux.Shell/ViewModels/PatchItemViewModel.cs"));
    foreach (var patch in catalogs.Values.SelectMany(p => p).DistinctBy(p => p.Id))
    {
        if (!readme.Contains(patch.Name, StringComparison.Ordinal)) yield return $"README.md does not name {patch.Name}";
        if (!notes.Contains($"\"{patch.Id}\" => new(\"", StringComparison.Ordinal)) yield return $"PatchNotes.cs has no plain note for {patch.Id}";
        if (!columns.Contains($"\"{patch.Id}\"", StringComparison.Ordinal)) yield return $"PatchItemViewModel.cs gives {patch.Id} no column";
    }
}
