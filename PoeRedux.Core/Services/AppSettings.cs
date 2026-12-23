using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Patches;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>
/// What PoE Redux remembers between runs: the selected game, and per game the file, the ticked patches and
/// each patch's options. Stored as JSON in %LOCALAPPDATA%\PoeRedux\settings.json.
/// </summary>
public sealed class AppSettings
{
    /// <summary>The window as the user left it, or null when its size was never changed.</summary>
    public WindowSize? Window { get; set; }

    private const int Version = 1;

    public static string FilePath { get; set; } = Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
        "PoeRedux", "settings.json");

    public PoeGame Game { get; set; } = PoeGame.PoE1;

    public Dictionary<PoeGame, GameSettings> Games { get; } = new()
    {
        [PoeGame.PoE1] = new GameSettings(),
        [PoeGame.PoE2] = new GameSettings(),
    };

    public GameSettings For(PoeGame game) => Games[game];

    /// <summary>
    /// The file was there but could not be read: its choices may only be out of reach for a moment, so the caller saves
    /// only after the player changed something (SC-5), and <see cref="Save"/> first keeps a copy of the old file.
    /// </summary>
    public bool WasUnreadable { get; private set; }

    // What the file holds now, so a save without a change writes nothing (SC-2).
    private string? _written;

    /// <summary>Reads the settings file; a missing or unreadable file gives the defaults.</summary>
    public static AppSettings Load()
    {
        var settings = new AppSettings();
        if (!File.Exists(FilePath))
            return settings;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(FilePath)) is not JsonObject root)
                return settings;
            if (root["game"] is JsonValue g && g.TryGetValue<string>(out var game) && Enum.TryParse<PoeGame>(game, out var parsed))
                settings.Game = parsed;
            settings.Window = WindowSize.FromJson(root["window"] as JsonObject);
            if (root["games"] is JsonObject games)
            {
                foreach (var key in Enum.GetValues<PoeGame>())
                {
                    if (games[key.ToString()] is JsonObject saved)
                        settings.Games[key] = GameSettings.FromJson(saved);
                }
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep the unreadable file for a bug report and start from the defaults.
            settings.WasUnreadable = true;
            try { File.Copy(FilePath, UnreadableCopy, true); } catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return settings;
        }
        settings._written = settings.ToJsonText();
        return settings;
    }

    private static string UnreadableCopy => FilePath + ".unreadable";

    /// <summary>Writes the settings when they differ from the file, and says whether it wrote.</summary>
    /// <exception cref="IOException">The file or its folder cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file or its folder cannot be written.</exception>
    public bool Save()
    {
        var text = ToJsonText();
        if (text == _written)
            return false;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        // Never replace choices that were only out of reach before a copy of them exists; a failed copy stops the save.
        if (WasUnreadable && File.Exists(FilePath) && !File.Exists(UnreadableCopy))
            File.Copy(FilePath, UnreadableCopy);
        BusyFile.Write(FilePath, text, BusyFile.ShortPatience);
        _written = text;
        WasUnreadable = false;
        return true;
    }

    private string ToJsonText()
    {
        var games = new JsonObject();
        foreach (var (game, settings) in Games)
            games[game.ToString()] = settings.ToJson();
        var root = new JsonObject
        {
            ["version"] = Version,
            ["game"] = Game.ToString(),
            ["games"] = games,
        };
        if (Window is { } window)
            root["window"] = window.ToJson();
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}

/// <summary>The size of the window when it is not maximized, in units that do not depend on the display scale.</summary>
public sealed record WindowSize(double Width, double Height, bool Maximized)
{
    /// <summary>
    /// The size to open with on a screen with <paramref name="freeWidth"/> x <paramref name="freeHeight"/> units free:
    /// not below the smallest size, and never larger than the free part, even when that is smaller still.
    /// </summary>
    public WindowSize Fit(double minWidth, double minHeight, double freeWidth, double freeHeight) =>
        this with { Width = Math.Min(Math.Max(Width, minWidth), freeWidth), Height = Math.Min(Math.Max(Height, minHeight), freeHeight) };

    internal JsonObject ToJson() => new() { ["width"] = Width, ["height"] = Height, ["maximized"] = Maximized };

    internal static WindowSize? FromJson(JsonObject? json) =>
        json?["width"] is JsonValue w && w.TryGetValue<double>(out var width) && width is > 0 and < 100_000
        && json["height"] is JsonValue h && h.TryGetValue<double>(out var height) && height is > 0 and < 100_000
            ? new(width, height, json["maximized"] is JsonValue m && m.TryGetValue<bool>(out var maximized) && maximized)
            : null;
}

public sealed class GameSettings
{
    /// <summary>Content.ggpk or _.index.bin.</summary>
    public string Path { get; set; } = "";

    /// <summary>How many game files are remembered (RI-1).</summary>
    public const int MaxRecent = 5;

    /// <summary>The game files that an Apply used, newest first.</summary>
    public List<string> Recent { get; } = [];

    /// <summary>
    /// Puts <paramref name="path"/> first in <see cref="Recent"/>. Of too many, the oldest go, except those that
    /// <paramref name="mustStay"/> names: a patched install has to stay easy to find (RI-4).
    /// </summary>
    public void Remember(string path, Func<string, bool> mustStay)
    {
        path = System.IO.Path.GetFullPath(path);
        Recent.RemoveAll(p => BackupStore.SameFile(p, path));
        Recent.Insert(0, path);
        for (var i = Recent.Count - 1; i > 0 && Recent.Count > MaxRecent; i--)
        {
            if (!mustStay(Recent[i]))
                Recent.RemoveAt(i);
        }
    }

    /// <summary>Ids of the ticked patches, or null when the user never changed the selection.</summary>
    public HashSet<string>? Selected { get; set; }

    /// <summary>Options per patch id, as <see cref="IPatchSettings.SaveSettings"/> wrote them.</summary>
    public Dictionary<string, JsonObject> PatchSettings { get; } = new(StringComparer.Ordinal);

    /// <summary>What the last successful Apply put into the game, or null when nothing is known, as after an update of the app.</summary>
    public AppliedState? Applied { get; set; }

    /// <summary>The running search for the patch that breaks the game, or null.</summary>
    public PatchSearch? Search { get; set; }

    /// <summary>Which choices of a patch the game had, per patch id, as <see cref="ChoiceMemory"/> wrote them.</summary>
    private readonly Dictionary<string, JsonObject> _memories = new(StringComparer.Ordinal);

    // The mod lines this game was seen with, as LineMemory wrote them.
    private JsonObject? _lines;

    /// <summary>Copies the saved options into <paramref name="patches"/>.</summary>
    public void ApplyTo(IEnumerable<IPatch> patches)
    {
        foreach (var patch in patches.OfType<IPatchSettings>())
        {
            var id = ((IPatch)patch).Id;
            if (PatchSettings.TryGetValue(id, out var saved))
                patch.LoadSettings(saved.DeepClone().AsObject());
            else
                patch.ResetSettings();
        }
        foreach (var patch in patches)
        {
            if (patch is IGameChoices choices)
                choices.Memory.Load(_memories.GetValueOrDefault(patch.Id));
            if (patch is ColorMods mods)
                mods.Listed.Load(_lines);
        }
    }

    /// <summary>Takes the options and selection from <paramref name="patches"/>.</summary>
    public void CaptureFrom(IEnumerable<IPatch> patches, IEnumerable<string> selectedIds)
    {
        PatchSettings.Clear();
        _memories.Clear();
        foreach (var patch in patches)
        {
            if (patch is IPatchSettings settings && settings.SaveSettings() is { } saved)
                PatchSettings[patch.Id] = saved;
            if (patch is IGameChoices choices && choices.Memory.ToJson() is { } memory)
                _memories[patch.Id] = memory;
            if (patch is ColorMods mods)
                _lines = mods.Listed.ToJson();
        }
        Selected = selectedIds.ToHashSet(StringComparer.Ordinal);
    }

    internal JsonObject ToJson()
    {
        var json = new JsonObject { ["path"] = Path };
        if (Recent.Count > 0)
            json["recent"] = new JsonArray([.. Recent.Select(p => (JsonNode?)p)]);
        if (Selected is not null)
            json["selected"] = new JsonArray(Selected.Order(StringComparer.Ordinal).Select(s => (JsonNode?)s).ToArray());
        if (PatchSettings.Count > 0)
            json["patches"] = ById(PatchSettings);
        if (_memories.Count > 0)
            json["found"] = ById(_memories);
        if (_lines is not null)
            json["lines"] = _lines.DeepClone();
        if (Applied is not null)
            json["applied"] = Applied.ToJson();
        if (Search is not null)
            json["search"] = Search.ToJson();
        return json;

        static JsonObject ById(Dictionary<string, JsonObject> values)
        {
            var result = new JsonObject();
            foreach (var (id, value) in values.OrderBy(p => p.Key, StringComparer.Ordinal))
                result[id] = value.DeepClone();
            return result;
        }
    }

    internal static GameSettings FromJson(JsonObject json)
    {
        var settings = new GameSettings();
        if (json["path"] is JsonValue p && p.TryGetValue<string>(out var path))
            settings.Path = path;
        if (json["recent"] is JsonArray recent)
            settings.Recent.AddRange(recent.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : null).OfType<string>()
                .Where(System.IO.Path.IsPathFullyQualified).Where(s => !s.Contains('\0')).Distinct(StringComparer.OrdinalIgnoreCase));
        if (json["selected"] is JsonArray selected)
            settings.Selected = selected.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToHashSet(StringComparer.Ordinal);
        Read(settings.PatchSettings, json["patches"]);
        Read(settings._memories, json["found"]);
        settings._lines = (json["lines"] as JsonObject)?.DeepClone().AsObject();
        settings.Applied = AppliedState.FromJson(json["applied"]);
        settings.Search = PatchSearch.FromJson(json["search"]);
        return settings;

        static void Read(Dictionary<string, JsonObject> values, JsonNode? node)
        {
            if (node is not JsonObject byId)
                return;
            foreach (var (id, value) in byId)
            {
                if (value is JsonObject o)
                    values[id] = o.DeepClone().AsObject();
            }
        }
    }
}
