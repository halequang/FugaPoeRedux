using PoeRedux.Patches;
using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>
/// The patches that the last successful Apply put into one install, with their options. The AS rules are in
/// docs/product/requirements.md. It is a memory of the app, not a reading of the game: an update of the game shows up
/// only through the replaced files that the window counts (AS-4).
/// </summary>
public sealed class AppliedState
{
    private readonly Dictionary<string, string> _patches;

    private AppliedState(string install, Dictionary<string, string> patches) => (Install, _patches) = (install, patches);

    /// <summary>The game file the patches were applied to.</summary>
    public string Install { get; }

    /// <summary>Ids of the applied patches.</summary>
    public IEnumerable<string> Ids => _patches.Keys;

    /// <summary>What an Apply of <paramref name="applied"/> to <paramref name="install"/> put into the game (AS-1).</summary>
    public static AppliedState Of(string install, IEnumerable<IPatch> applied) =>
        new(Path.GetFullPath(install), applied.ToDictionary(p => p.Id, Options, StringComparer.Ordinal));

    // The options as the settings file has them, so that going back to the applied value matches again.
    private static string Options(IPatch patch) => (patch as IPatchSettings)?.SettingsInUse()?.ToJsonString() ?? "";

    /// <summary>
    /// Whether <paramref name="patch"/> as it is chosen now differs from what is in the game: switched on or off since, or
    /// with other options (AS-2). With files that the game replaced, every applied patch waits (AS-4). Null when this
    /// memory is of another install, so that no claim is made.
    /// </summary>
    public bool? Waits(IPatch patch, bool selected, string install, bool replaced)
    {
        if (!string.Equals(Path.GetFullPath(install).Replace('\\', '/'), Install.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
            return null;
        var applied = _patches.TryGetValue(patch.Id, out var options);
        if (applied && replaced)
            return true;
        if (selected != applied)
            return true;
        return selected && options != Options(patch);
    }

    internal JsonObject ToJson()
    {
        var patches = new JsonObject();
        foreach (var (id, options) in _patches.OrderBy(p => p.Key, StringComparer.Ordinal))
            patches[id] = options;
        return new JsonObject { ["install"] = Install, ["patches"] = patches };
    }

    /// <summary>The memory saved by <see cref="ToJson"/>, or null when it is missing or invalid: then no claim is made.</summary>
    internal static AppliedState? FromJson(JsonNode? json)
    {
        if (json is not JsonObject o || o["install"] is not JsonValue i || !i.TryGetValue<string>(out var install) || install.Length == 0
            || o["patches"] is not JsonObject byId)
            return null;
        var patches = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, value) in byId)
        {
            if (value is JsonValue v && v.TryGetValue<string>(out var options))
                patches[id] = options;
        }
        return new AppliedState(install, patches);
    }
}
