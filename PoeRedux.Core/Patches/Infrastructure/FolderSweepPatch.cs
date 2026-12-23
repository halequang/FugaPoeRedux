using LibBundle3.Nodes;
using PoeRedux.Helpers;
using System.Text.Json.Nodes;

namespace PoeRedux.Patches;

/// <summary>How much a <see cref="FolderSweepPatch"/> hides: a list that comes with PoE Redux, or the player's own.</summary>
public enum KeptChoice
{
    /// <summary>The default list: hides the most.</summary>
    Clean,

    /// <summary>The default list and what monsters cast.</summary>
    Safe,

    /// <summary>Any other list.</summary>
    Custom,
}

/// <summary>
/// A patch that changes every file of some types under one folder, except in the folders it keeps and in what
/// belongs to another patch (<see cref="Excluded"/>).
/// A kept entry is a path prefix: "a/boss" keeps a/boss/x.pet and also a/boss_room/x.pet. Before this was
/// configurable, that wider match kept a few more dangerous effects visible (maven_orb under maven, evil_red
/// under evil), so it stays.
/// </summary>
public abstract class FolderSweepPatch : IPatch, IPatchSettings, IGameChoices
{
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }

    /// <summary>Folder the patch walks, lowercase and '/'-separated.</summary>
    public abstract string Root { get; }

    public abstract IReadOnlyList<string> Extensions { get; }

    /// <summary>Folders and files under <see cref="Root"/> that belong to another patch: never changed by this one, whatever is kept.</summary>
    public virtual IReadOnlyList<string> Excluded => [];

    /// <summary>Kept folders out of the box: where the effect is the warning, such as boss attacks and dangerous ground.</summary>
    public abstract IReadOnlyList<string> DefaultKept { get; }

    /// <summary>What <see cref="KeptChoice.Safe"/> keeps on top of <see cref="DefaultKept"/>, or empty for a patch without this choice.</summary>
    public virtual IReadOnlyList<string> SafeKept => [];

    /// <summary>The choice that <see cref="Kept"/> is, by its folders alone. Choosing Custom changes nothing.</summary>
    public KeptChoice Choice
    {
        get => Kept.SetEquals(DefaultKept) ? KeptChoice.Clean
            : SafeKept.Count > 0 && Kept.SetEquals(DefaultKept.Concat(SafeKept)) ? KeptChoice.Safe
            : KeptChoice.Custom;
        set
        {
            if (value == KeptChoice.Custom)
                return;
            ResetSettings();
            if (value == KeptChoice.Safe)
                Kept.UnionWith(SafeKept);
        }
    }

    /// <summary>
    /// Id of the patch that changes the other files of the same effects, or null. Effects and Particles have a list each,
    /// but the game draws one effect from the files of both.
    /// </summary>
    public virtual string? PartnerId => null;

    /// <summary>Folders left as they are.</summary>
    public SortedSet<string> Kept { get; } = new(StringComparer.Ordinal);

    // Field initializers of a derived class run before this constructor, so DefaultKept is already set.
    protected FolderSweepPatch() => ResetSettings();

    /// <summary>The new content of <paramref name="file"/>.</summary>
    protected abstract FileTransform TransformFor(FileNode file);

    public void Collect(DirectoryNode root, PatchPlan plan)
    {
        Search = null;
        if (GameTree.FindDirectory(root, Root) is not { } dir)
            return;
        Search = new ChoiceSearch(Kept);
        Sweep(dir, Root, [.. Kept, .. Excluded], plan);
    }

    public ChoiceSearch? Search { get; private set; }
    public ChoiceMemory Memory { get; } = new();
    public bool IsDefaultChoice(string choice) => DefaultKept.Contains(choice) || SafeKept.Contains(choice);

    // Every file type that a patch of this kind changes.
    private static readonly string[] EffectTypes = [".pet", ".trl", ".epk", ".ao"];

    /// <summary>
    /// Whether this patch can have files at <paramref name="path"/>, so that keeping it can make a difference. The lists
    /// also hold single files, and those are of one type.
    /// </summary>
    public virtual bool CanHaveFilesIn(string path) =>
        path.StartsWith(Root + "/", StringComparison.Ordinal)
        && (!Array.Exists(EffectTypes, t => path.EndsWith(t, StringComparison.OrdinalIgnoreCase))
            || Extensions.Any(t => path.EndsWith(t, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether this patch changes the file at <paramref name="path"/> when nothing is kept.</summary>
    public bool CanChange(string path) =>
        Extensions.Any(t => path.EndsWith(t, StringComparison.OrdinalIgnoreCase))
        && path.StartsWith(Root + "/", StringComparison.Ordinal)
        && !Excluded.Any(s => path.StartsWith(s, StringComparison.Ordinal));

    /// <summary>The kept entry that covers <paramref name="folder"/>, the folder itself first, or null when none does.</summary>
    public string? KeptBy(string folder) =>
        Kept.Contains(folder) ? folder : Kept.FirstOrDefault(s => (folder + "/").StartsWith(s, StringComparison.Ordinal));

    /// <summary>Whether this patch leaves <paramref name="folder"/> alone, by the same match on the start of a path as the walk.</summary>
    public bool LeavesAlone(string folder) =>
        Kept.Concat(Excluded).Any(s => (folder + "/").StartsWith(s, StringComparison.Ordinal));

    // Walks a folder; a kept or excluded folder is skipped whole, without looking at its files. skip holds the kept and
    // excluded prefixes that can still match below this folder: most folders have none, and there are over 100 in all.
    private void Sweep(DirectoryNode dir, string path, string[] skip, PatchPlan plan)
    {
        foreach (var node in dir.Children)
        {
            var file = node as FileNode;
            if (file is not null && !GameTree.HasExtension(file, Extensions))
                continue;
            var nodePath = "";
            if (skip.Length > 0)
            {
                nodePath = path + "/" + node.Name;
                if (Array.Exists(skip, s => nodePath.StartsWith(s, StringComparison.Ordinal)))
                {
                    LookFor([.. Search!.Chosen], node, nodePath);
                    continue;
                }
            }
            if (file is not null)
                plan.Add(file, TransformFor(file));
            else if (node is DirectoryNode child)
                Sweep(child, nodePath, skip.Length == 0 ? skip : Below(nodePath + "/", skip), plan);
        }
    }

    // Finds the kept entries that match a file in a skipped folder. Stops as soon as each entry that can match has one.
    private void LookFor(string[] kept, ITreeNode node, string path)
    {
        var inside = path + "/";
        kept = Array.FindAll(kept, k => !Search!.Found(k)
            && (path.StartsWith(k, StringComparison.Ordinal) || (node is DirectoryNode && k.StartsWith(inside, StringComparison.Ordinal))));
        if (kept.Length == 0)
            return;
        if (node is DirectoryNode dir)
        {
            foreach (var child in dir.Children)
                LookFor(kept, child, inside + child.Name);
        }
        else if (node is FileNode file && GameTree.HasExtension(file, Extensions))
        {
            foreach (var entry in kept)
                Search!.Add(entry);
        }
    }

    private static string[] Below(string folder, string[] skip) =>
        Array.FindAll(skip, s => s.StartsWith(folder, StringComparison.Ordinal));

    private const string SafeName = "safe";

    public JsonObject? SaveSettings()
    {
        var defaults = DefaultKept.ToHashSet(StringComparer.Ordinal);
        var added = Kept.Where(k => !defaults.Contains(k)).Select(k => (JsonNode?)k).ToArray();
        var removed = DefaultKept.Where(k => !Kept.Contains(k)).Select(k => (JsonNode?)k).ToArray();
        if (added.Length == 0 && removed.Length == 0)
            return null;
        var settings = new JsonObject();
        // The name, so that a later version with a longer Safe list uses that one. The folders stay for versions
        // that do not know the name.
        if (Choice == KeptChoice.Safe) settings["choice"] = SafeName;
        if (added.Length > 0) settings["keep"] = new JsonArray(added);
        if (removed.Length > 0) settings["dontKeep"] = new JsonArray(removed);
        return settings;
    }

    public void LoadSettings(JsonObject settings)
    {
        ResetSettings();
        if (SafeKept.Count > 0 && settings["choice"] is JsonValue choice && choice.TryGetValue<string>(out var name) && name == SafeName)
        {
            Choice = KeptChoice.Safe;
            return;
        }
        foreach (var path in Strings(settings["keep"]))
        {
            if (path.StartsWith(Root + "/", StringComparison.Ordinal))
                Kept.Add(path);
        }
        foreach (var path in Strings(settings["dontKeep"]))
            Kept.Remove(path);
    }

    public void ResetSettings()
    {
        Kept.Clear();
        foreach (var path in DefaultKept)
            Kept.Add(path);
    }

    private static IEnumerable<string> Strings(JsonNode? node) =>
        node is JsonArray array
            ? array.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : null).OfType<string>()
            : [];
}
