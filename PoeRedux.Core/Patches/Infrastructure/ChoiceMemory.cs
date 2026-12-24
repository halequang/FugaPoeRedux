using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace PoeRedux.Patches;

/// <summary>
/// A patch whose choices name things in the game, such as folders or mod lines, that an update can move or remove.
/// </summary>
public interface IGameChoices
{
    /// <summary>What the last run looked for, or null when it could not look or had nothing to look for.</summary>
    ChoiceSearch? Search { get; }

    ChoiceMemory Memory { get; }

    /// <summary>Whether the choice comes with PoE Redux, so that a newer version can correct it.</summary>
    bool IsDefaultChoice(string choice);
}

/// <summary>The choices of one run, and which of them the game has. Safe to add to from several threads.</summary>
public sealed class ChoiceSearch(IEnumerable<string> chosen)
{
    private readonly ConcurrentDictionary<string, bool> _found = new(StringComparer.Ordinal);

    public IReadOnlySet<string> Chosen { get; } = chosen.ToHashSet(StringComparer.Ordinal);

    public bool Found(string choice) => _found.ContainsKey(choice);

    internal void Add(string name)
    {
        if (Chosen.Contains(name))
            _found.TryAdd(name, true);
    }
}

/// <summary>
/// Which choices the game had at the last successful Apply. Only a choice that was there once and is not any more is
/// gone: the defaults may name folders that a game never had.
/// </summary>
public sealed class ChoiceMemory
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _gone = new(StringComparer.Ordinal);
    private readonly HashSet<string> _absent = new(StringComparer.Ordinal);

    /// <summary>Choices that went missing in the last Apply. They are reported once.</summary>
    public IReadOnlyList<string> JustGone { get; private set; } = [];

    /// <summary>Whether <paramref name="choice"/> went missing, in the last Apply or an earlier one, and did not come back.</summary>
    public bool IsGone(string choice) => _gone.Contains(choice);

    /// <summary>Whether the last Apply found <paramref name="choice"/>.</summary>
    public bool WasFound(string choice) => _seen.Contains(choice);

    /// <summary>
    /// Whether the last Apply that looked for <paramref name="choice"/> did not find it, whether or not the game ever had it.
    /// False for a choice that no Apply looked for.
    /// </summary>
    public bool IsAbsent(string choice) => _absent.Contains(choice);

    /// <summary>All gone choices, also those the user has removed since.</summary>
    public IEnumerable<string> Gone => _gone.Order(StringComparer.Ordinal);

    /// <summary>
    /// Remembers what the run of each patch found. Only for a run that succeeded. A patch that failed in it did not finish
    /// looking, so it keeps what it knew.
    /// </summary>
    public static void Remember(IEnumerable<IPatch> patches, Services.PatchResult result)
    {
        foreach (var patch in patches)
        {
            if (patch is IGameChoices choices)
                choices.Memory.Update(result.Failed?.Any(f => f.Patch == patch) == true ? null : choices.Search);
        }
    }

    private void Update(ChoiceSearch? search)
    {
        JustGone = [];
        if (search is null)
            return;
        var missing = search.Chosen.Where(c => !search.Found(c)).ToList();
        JustGone = missing.Where(c => _seen.Contains(c) && !_gone.Contains(c)).Order(StringComparer.Ordinal).ToList();
        _gone.IntersectWith(missing);
        _gone.UnionWith(JustGone);
        _absent.ExceptWith(search.Chosen);
        _absent.UnionWith(missing);
        _seen.Clear();
        _seen.UnionWith(search.Chosen.Where(search.Found));
    }

    public JsonObject? ToJson()
    {
        var json = new JsonObject();
        if (_seen.Count > 0) json["seen"] = Array(_seen);
        if (_gone.Count > 0) json["gone"] = Array(_gone);
        if (_absent.Count > 0) json["absent"] = Array(_absent);
        return json.Count > 0 ? json : null;

        static JsonArray Array(HashSet<string> names) => new([.. names.Order(StringComparer.Ordinal).Select(n => (JsonNode?)n)]);
    }

    /// <summary>Takes over what <see cref="ToJson"/> wrote. Unknown or invalid values are ignored.</summary>
    public void Load(JsonObject? json)
    {
        JustGone = [];
        Read(_seen, json?["seen"]);
        Read(_gone, json?["gone"]);
        Read(_absent, json?["absent"]);

        static void Read(HashSet<string> names, JsonNode? node)
        {
            names.Clear();
            if (node is JsonArray array)
                names.UnionWith(array.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : null).OfType<string>());
        }
    }
}
