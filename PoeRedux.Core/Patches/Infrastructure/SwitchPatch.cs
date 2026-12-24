using System.Text.Json.Nodes;

namespace PoeRedux.Patches;

/// <summary>One part of a patch that can be turned off on its own.</summary>
/// <param name="Id">Stable key for saved settings.</param>
/// <param name="Name">What the player sees in game, such as "Fog".</param>
/// <param name="OnByDefault">False for a switch that starts off.</param>
public sealed record PatchSwitch(string Id, string Name, Func<string, string> Edit, bool OnByDefault = true);

/// <summary>
/// A patch made of independent switches, on by default unless a switch says otherwise. The settings store only the
/// switches that differ from their defaults, so a switch added in a later version starts at its default.
/// </summary>
public abstract class SwitchPatch : IPatch, IPatchSettings, IPatchParts
{
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }
    public abstract IReadOnlyList<PatchSwitch> Switches { get; }

    /// <summary>What a switch that is on does, shown above the switches.</summary>
    public virtual string SwitchHeader => "Removed";

    /// <summary>Ids of the switches turned off. Starts with the switches that are off by default.</summary>
    public HashSet<string> Off => field ??= DefaultOff();

    public IEnumerable<PatchSwitch> OnSwitches => Switches.Where(s => !Off.Contains(s.Id));

    public bool NothingChosen => !OnSwitches.Any();

    public abstract void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan);

    /// <summary>Which switches found nothing in the last run. <see cref="Collect"/> starts it, also when no switch is on.</summary>
    public PartReport Parts { get; } = new();

    protected void BeginParts() => Parts.Begin(OnSwitches.Select(s => (s.Id, s.Name)));

    /// <summary>Notes which switches would change the original text of <paramref name="file"/>. Call <see cref="BeginParts"/> first.</summary>
    protected void LookForParts(PatchPlan plan, LibBundle3.Nodes.FileNode file, Func<byte[], string> decode)
    {
        var (search, on) = (Parts.Search, OnSwitches.ToArray());
        plan.Look(file, bytes =>
        {
            // Most switches are found in the first files; the others cost an edit in each file.
            var open = Array.FindAll(on, s => !search.Found(s.Id));
            if (open.Length == 0)
                return [];
            var text = decode(bytes);
            return open.Where(s => s.Edit(text) != text).Select(s => s.Id);
        }, search);
    }

    /// <summary>The text after every switch that is on has edited it.</summary>
    protected string ApplySwitches(string text) => OnSwitches.Aggregate(text, (current, s) => s.Edit(current));

    private HashSet<string> DefaultOff() =>
        new(Switches.Where(s => !s.OnByDefault).Select(s => s.Id), StringComparer.Ordinal);

    public virtual JsonObject? SaveSettings()
    {
        var off = Switches.Where(s => s.OnByDefault && Off.Contains(s.Id)).Select(s => (JsonNode?)s.Id).ToArray();
        var on = Switches.Where(s => !s.OnByDefault && !Off.Contains(s.Id)).Select(s => (JsonNode?)s.Id).ToArray();
        if (off.Length == 0 && on.Length == 0)
            return null;
        var settings = new JsonObject();
        if (off.Length > 0)
            settings["off"] = new JsonArray(off);
        if (on.Length > 0)
            settings["on"] = new JsonArray(on);
        return settings;
    }

    public virtual void LoadSettings(JsonObject settings, Action<string>? ignored = null)
    {
        ResetSettings();
        var known = Switches.ToDictionary(s => s.Id, StringComparer.Ordinal);
        bool IsKnown(string id) => known.ContainsKey(id) || IsOldSwitch(id);
        foreach (var id in SavedValue.Strings(settings["off"], "off", ignored, IsKnown))
        {
            if (known.TryGetValue(id, out var s) && s.OnByDefault)
                Off.Add(id);
        }
        foreach (var id in SavedValue.Strings(settings["on"], "on", ignored, IsKnown))
        {
            if (known.TryGetValue(id, out var s) && !s.OnByDefault)
                Off.Remove(id);
        }
    }

    /// <summary>A switch of an earlier version that the patch still reads itself.</summary>
    protected virtual bool IsOldSwitch(string id) => false;

    public virtual void ResetSettings()
    {
        Off.Clear();
        Off.UnionWith(DefaultOff());
    }
}
