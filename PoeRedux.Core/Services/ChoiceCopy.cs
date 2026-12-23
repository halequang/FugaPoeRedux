using PoeRedux.Patches;
using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>
/// Takes the choices of one game along to the other: which patches are on, and the options that mean the same in both.
/// The CG rules are in docs/product/requirements.md.
/// </summary>
public sealed class ChoiceCopy
{
    /// <summary>
    /// The patches whose options are copied. The options of the others name things of one game: mod lines, icons, unique
    /// items and folders. Loading would accept those of the wrong game, so only what is listed here goes along (CG-3).
    /// </summary>
    public static IReadOnlyList<string> WithOptions { get; } = ["camera", "minimap", "environment", "light", "post-process"];

    private readonly HashSet<string> _shared;
    private readonly HashSet<string>? _selected;
    private readonly Dictionary<string, JsonObject> _options;

    private ChoiceCopy(GameSettings target, HashSet<string> shared)
    {
        _shared = shared;
        _selected = target.Selected is { } selected ? [.. selected] : null;
        _options = WithOptions.Where(target.PatchSettings.ContainsKey).ToDictionary(id => id, id => target.PatchSettings[id].DeepClone().AsObject());
    }

    /// <summary>
    /// Copies the choices and returns what brings the old ones back. A patch that only one of the games has stays as it is
    /// in <paramref name="to"/> (CG-5), and so does everything else there, such as the game file.
    /// </summary>
    public static ChoiceCopy Copy(GameSettings from, IEnumerable<IPatch> fromPatches, GameSettings to, IEnumerable<IPatch> toPatches)
    {
        var shared = fromPatches.Select(p => p.Id).Intersect(toPatches.Select(p => p.Id)).ToHashSet(StringComparer.Ordinal);
        var before = new ChoiceCopy(to, shared);
        to.Selected = [.. (from.Selected ?? []).Where(shared.Contains), .. (to.Selected ?? []).Where(id => !shared.Contains(id))];
        SetOptions(to, from.PatchSettings);
        return before;
    }

    /// <summary>Brings back what <see cref="Copy"/> replaced. Choices that it did not copy stay as they are now.</summary>
    public void Undo(GameSettings target)
    {
        var others = (target.Selected ?? []).Where(id => !_shared.Contains(id)).ToList();
        target.Selected = _selected is null && others.Count == 0 ? null : [.. (_selected ?? []).Where(_shared.Contains), .. others];
        SetOptions(target, _options);
    }

    // Options at their defaults are not in the settings, so a missing entry is copied as well.
    private static void SetOptions(GameSettings target, IReadOnlyDictionary<string, JsonObject> source)
    {
        foreach (var id in WithOptions)
        {
            if (source.TryGetValue(id, out var options))
                target.PatchSettings[id] = options.DeepClone().AsObject();
            else
                target.PatchSettings.Remove(id);
        }
    }
}
