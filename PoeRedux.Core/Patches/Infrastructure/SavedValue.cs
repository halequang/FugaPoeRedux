using System.Text.Json;
using System.Text.Json.Nodes;

namespace PoeRedux.Patches;

/// <summary>
/// Reads values from the settings file. One that is there but not valid is left out, and named to the caller for the
/// log. The SR rules are in docs/product/requirements.md.
/// </summary>
internal static class SavedValue
{
    // Enough to recognise the value; a whole list would hide the other lines of the log.
    private const int Shown = 100;

    /// <summary>Reads one value, and says whether it was there and valid.</summary>
    public static bool Read<T>(JsonNode? node, string name, Action<string>? ignored, out T value, Func<T, bool>? valid = null)
    {
        if (node is JsonValue json && json.TryGetValue(out value!) && valid?.Invoke(value) != false)
            return true;
        value = default!;
        Ignore(node, name, ignored);
        return false;
    }

    /// <summary>The valid strings of a list.</summary>
    public static List<string> Strings(JsonNode? node, string name, Action<string>? ignored, Func<string, bool>? valid = null)
    {
        var values = new List<string>();
        if (node is not JsonArray array)
        {
            Ignore(node, name, ignored);
            return values;
        }
        foreach (var item in array)
        {
            if (Read<string>(item, name, ignored, out var value, valid))
                values.Add(value);
        }
        return values;
    }

    /// <summary>The object, or null when there is none.</summary>
    public static JsonObject? Object(JsonNode? node, string name, Action<string>? ignored)
    {
        if (node is JsonObject json)
            return json;
        Ignore(node, name, ignored);
        return null;
    }

    private static void Ignore(JsonNode? node, string name, Action<string>? ignored)
    {
        if (node is null || ignored is null)
            return;
        var text = node.ToJsonString();
        ignored($"{name}: {(text.Length > Shown ? text[..Shown] + "…" : text)}");
    }
}
