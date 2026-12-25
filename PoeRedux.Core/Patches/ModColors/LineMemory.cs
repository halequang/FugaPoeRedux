using System.Text.Json.Nodes;

namespace PoeRedux.Patches.ModColors;

/// <summary>
/// The mod lines a game was seen with, so that those a league adds stand out until the player has seen them. The NL rules are
/// in docs/product/requirements.md.
/// </summary>
public sealed class LineMemory
{
    // A line that was removed stays here, so it is not new when it comes back.
    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private readonly HashSet<string> _new = new(StringComparer.Ordinal);

    public bool IsNew(string key) => _new.Contains(key);

    /// <summary>Takes in the list of the game as it is now. In the first one nothing is new (NL-3).</summary>
    public void Look(IReadOnlyCollection<string> keys)
    {
        if (_known.Count > 0)
            _new.UnionWith(keys.Where(k => !_known.Contains(k)));
        _known.UnionWith(keys);
    }

    /// <summary>The player has seen all of them (NL-4).</summary>
    public void MarkSeen() => _new.Clear();

    public JsonObject? ToJson()
    {
        if (_known.Count == 0)
            return null;
        // One text and not a list, so that the settings stay readable: PoE 1 had 456 lines and PoE 2 68 on 2026-12-23, and no key had a space.
        var json = new JsonObject { ["known"] = Join(_known) };
        if (_new.Count > 0)
            json["new"] = Join(_new);
        return json;

        static string Join(HashSet<string> keys) => string.Join(' ', keys.Order(StringComparer.Ordinal));
    }

    /// <summary>Takes over what <see cref="ToJson"/> wrote. Unknown or invalid values are ignored.</summary>
    public void Load(JsonObject? json)
    {
        Read(_known, json?["known"]);
        Read(_new, json?["new"]);

        static void Read(HashSet<string> keys, JsonNode? node)
        {
            keys.Clear();
            if (node is JsonValue value && value.TryGetValue<string>(out var text))
                keys.UnionWith(text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
