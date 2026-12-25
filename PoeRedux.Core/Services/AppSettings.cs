using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Patches;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>How much the window shows. Both show the same choices.</summary>
public enum UiMode
{
    Basic,
    Advanced,
}

/// <summary>
/// What PoE Redux remembers between runs: the selected game, and per game the file, the ticked patches and
/// each patch's options. Stored as JSON in %LOCALAPPDATA%\PoeRedux\settings.json.
/// </summary>
public sealed class AppSettings
{
    /// <summary>The window as the user left it, or null when its size was never changed.</summary>
    public WindowSize? Window { get; set; }

    /// <summary>Where the user moved the window, or null when they never did. Apart from the size, so that older versions still read that (WP-4).</summary>
    public WindowPlace? Place { get; set; }

    /// <summary>The language the player chose, or null while it follows Windows (LG-2).</summary>
    public Language? Language { get; set; }

    /// <summary>
    /// Basic or Advanced, or null for settings from before there was a choice: those players know the whole list, so they
    /// keep it (MO-9).
    /// </summary>
    public UiMode? Mode { get; set; }

    /// <summary>The version whose Update button the player hid, such as "1.2.6", or null (UN-6).</summary>
    public string? HiddenUpdate { get; set; }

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

    /// <summary>Why the file could not be read, for the log (SR-1).</summary>
    public Exception? ReadError { get; private set; }

    /// <summary>Values of the file that are not valid and went back to their defaults, with their names (SR-2).</summary>
    public IReadOnlyList<string> Ignored => _ignored;

    private readonly List<string> _ignored = [];

    // What the file holds now, so a save without a change writes nothing (SC-2).
    private string? _written;

    // A name that is there twice would only throw later, when the value is read.
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    /// <summary>Reads the settings file; a missing or unreadable file gives the defaults.</summary>
    public static AppSettings Load()
    {
        var settings = new AppSettings();
        if (!File.Exists(FilePath))
        {
            // Saved with the first choice, or the next start would take this player for one who knows the list.
            settings.Mode = UiMode.Basic;
            return settings;
        }
        try
        {
            if (JsonNode.Parse(File.ReadAllText(FilePath), null, Strict) is not JsonObject root)
                throw new JsonException("The file does not hold settings.");
            var ignored = settings._ignored.Add;
            if (SavedValue.Read<string>(root["game"], "game", ignored, out var game, g => Enum.TryParse<PoeGame>(g, out var known) && Enum.IsDefined(known)))
                settings.Game = Enum.Parse<PoeGame>(game);
            settings.Language = ReadLanguage(root, ignored);
            if (SavedValue.Read<string>(root["uiMode"], "uiMode", ignored, out var mode, m => m is "basic" or "advanced"))
                settings.Mode = mode == "basic" ? UiMode.Basic : UiMode.Advanced;
            if (SavedValue.Read<string>(root["hiddenUpdate"], "hiddenUpdate", ignored, out var hidden, h => System.Version.TryParse(h, out _)))
                settings.HiddenUpdate = hidden;
            settings.Window = WindowSize.FromJson(root["window"] as JsonObject);
            if (settings.Window is null && root["window"] is { } window)
                ignored("window: " + window.ToJsonString());
            settings.Place = WindowPlace.FromJson(root["windowPlace"] as JsonObject);
            if (settings.Place is null && root["windowPlace"] is { } place)
                ignored("windowPlace: " + place.ToJsonString());
            if (SavedValue.Object(root["games"], "games", ignored) is { } games)
            {
                foreach (var key in Enum.GetValues<PoeGame>())
                {
                    if (SavedValue.Object(games[key.ToString()], key.ToString(), ignored) is { } saved)
                        settings.Games[key] = GameSettings.FromJson(saved, text => ignored($"{key} {text}"));
                }
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep the unreadable file for a bug report and start from the defaults.
            settings.WasUnreadable = true;
            settings.ReadError = e;
            try { File.Copy(FilePath, UnreadableCopy, true); } catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return settings;
        }
        settings._written = settings.ToJsonText();
        return settings;
    }

    /// <summary>The language alone, for a message before the window exists. It changes nothing, whatever the file holds.</summary>
    public static Language? SavedLanguage()
    {
        try { return File.Exists(FilePath) && JsonNode.Parse(File.ReadAllText(FilePath), null, Strict) is JsonObject root ? ReadLanguage(root) : null; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    // The usual codes of the languages, so that the file reads well by hand.
    private static Language? ReadLanguage(JsonObject root, Action<string>? ignored = null) =>
        SavedValue.Read<string>(root["language"], "language", ignored, out var code, c => c is "en" or "vi")
            ? code switch { "en" => Services.Language.English, "vi" => Services.Language.Vietnamese, _ => null }
            : null;

    /// <summary>Where a file that could not be read is kept.</summary>
    public static string UnreadableCopy => FilePath + ".unreadable";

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
        if (Language is { } language)
            root["language"] = language == Services.Language.Vietnamese ? "vi" : "en";
        if (Mode is { } mode)
            root["uiMode"] = mode == UiMode.Basic ? "basic" : "advanced";
        if (HiddenUpdate is { } hidden)
            root["hiddenUpdate"] = hidden;
        if (Window is { } window)
            root["window"] = window.ToJson();
        if (Place is { } place)
            root["windowPlace"] = place.ToJson();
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

    /// <summary>The patches that were on before the player chose a preset, for Custom to bring back (QP-1), or null.</summary>
    public HashSet<string>? Own { get; set; }

    /// <summary>Options per patch id, as <see cref="IPatchSettings.SaveSettings"/> wrote them.</summary>
    public Dictionary<string, JsonObject> PatchSettings { get; } = new(StringComparer.Ordinal);

    /// <summary>The sets of choices that the player saved for this game, and the one that a switch kept (PF-3).</summary>
    public List<Profile> Profiles { get; } = [];

    /// <summary>What the last successful Apply put into the game, or null when nothing is known, as after an update of the app.</summary>
    public AppliedState? Applied { get; set; }

    private readonly List<LastBackupCheck> _checks = [];

    /// <summary>The last good check of the backup of <paramref name="install"/>, or null (BC-8).</summary>
    public LastBackupCheck? CheckOf(string install) => _checks.Find(c => BackupStore.SameFile(c.Install, install));

    /// <summary>Remembers a good check of <paramref name="install"/>, or with null forgets the last one (BC-9).</summary>
    /// <returns>Whether that changed something.</returns>
    public bool SetCheck(string install, LastBackupCheck? check)
    {
        var changed = _checks.RemoveAll(c => BackupStore.SameFile(c.Install, install)) > 0;
        if (check is null)
            return changed;
        _checks.Insert(0, check);
        if (_checks.Count > MaxRecent)
            _checks.RemoveRange(MaxRecent, _checks.Count - MaxRecent);
        return true;
    }

    /// <summary>The running search for the patch that breaks the game, or null.</summary>
    public PatchSearch? Search { get; set; }

    /// <summary>Which choices of a patch the game had, per patch id, as <see cref="ChoiceMemory"/> wrote them.</summary>
    private readonly Dictionary<string, JsonObject> _memories = new(StringComparer.Ordinal);

    // The mod lines this game was seen with, as LineMemory wrote them.
    private JsonObject? _lines;

    /// <summary>Copies the saved options into <paramref name="patches"/>.</summary>
    /// <param name="ignored">Gets each saved value that is not valid, with its name.</param>
    public void ApplyTo(IEnumerable<IPatch> patches, Action<string>? ignored = null)
    {
        if (ignored is not null)
        {
            var known = patches.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var id in (Selected ?? []).Concat(Own ?? []).Concat(PatchSettings.Keys).Where(id => !known.Contains(id)).Distinct())
                ignored($"unknown patch: {id}");
        }
        foreach (var patch in patches.OfType<IPatchSettings>())
        {
            var id = ((IPatch)patch).Id;
            if (PatchSettings.TryGetValue(id, out var saved))
                patch.LoadSettings(saved.DeepClone().AsObject(), ignored is null ? null : text => ignored($"{id} {text}"));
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
            json["selected"] = List(Selected);
        if (Own is not null)
            json["own"] = List(Own);
        if (PatchSettings.Count > 0)
            json["patches"] = ById(PatchSettings);
        if (_memories.Count > 0)
            json["found"] = ById(_memories);
        if (Profiles.Count > 0)
            json["profiles"] = new JsonArray([.. Profiles.Select(p => (JsonNode?)p.ToJson())]);
        if (_lines is not null)
            json["lines"] = _lines.DeepClone();
        if (Applied is not null)
            json["applied"] = Applied.ToJson();
        if (_checks.Count > 0)
            json["checks"] = new JsonArray([.. _checks.Select(c => (JsonNode?)c.ToJson())]);
        if (Search is not null)
            json["search"] = Search.ToJson();
        return json;

        static JsonArray List(HashSet<string> ids) => new(ids.Order(StringComparer.Ordinal).Select(s => (JsonNode?)s).ToArray());

        static JsonObject ById(Dictionary<string, JsonObject> values)
        {
            var result = new JsonObject();
            foreach (var (id, value) in values.OrderBy(p => p.Key, StringComparer.Ordinal))
                result[id] = value.DeepClone();
            return result;
        }
    }

    internal static GameSettings FromJson(JsonObject json, Action<string>? ignored = null)
    {
        var settings = new GameSettings();
        if (SavedValue.Read<string>(json["path"], "path", ignored, out var path))
            settings.Path = path;
        settings.Recent.AddRange(SavedValue.Strings(json["recent"], "recent", ignored)
            .Where(System.IO.Path.IsPathFullyQualified).Where(s => !s.Contains('\0')).Distinct(StringComparer.OrdinalIgnoreCase));
        var selected = SavedValue.Strings(json["selected"], "selected", ignored);
        if (json["selected"] is JsonArray)
            settings.Selected = selected.ToHashSet(StringComparer.Ordinal);
        var own = SavedValue.Strings(json["own"], "own", ignored);
        if (own.Count > 0)
            settings.Own = own.ToHashSet(StringComparer.Ordinal);
        Read(settings.PatchSettings, json["patches"], "patches", ignored);
        // What the app noted for itself is no choice of the player, so it is left out without a word.
        Read(settings._memories, json["found"], "found", null);
        settings._lines = (json["lines"] as JsonObject)?.DeepClone().AsObject();
        if (json["profiles"] is JsonArray profiles)
        {
            foreach (var saved in profiles)
            {
                if (SavedValue.Object(saved, "profiles", ignored) is { } o && Profile.FromJson(o, ignored) is { } profile
                    && !(profile.IsBefore && settings.Profiles.Any(p => p.IsBefore)))
                    settings.Profiles.Add(profile.IsBefore ? profile : profile with { Name = Profile.FreeName(profile.Name, settings.Profiles) });
            }
        }
        else if (json["profiles"] is { } other)
            ignored?.Invoke("profiles: " + other.GetValueKind());
        settings.Applied = AppliedState.FromJson(json["applied"]);
        settings._checks.AddRange((json["checks"] as JsonArray ?? []).Select(LastBackupCheck.FromJson).OfType<LastBackupCheck>().Take(MaxRecent));
        settings.Search = PatchSearch.FromJson(json["search"]);
        return settings;

        static void Read(Dictionary<string, JsonObject> values, JsonNode? node, string name, Action<string>? ignored)
        {
            if (SavedValue.Object(node, name, ignored) is not { } byId)
                return;
            foreach (var (id, value) in byId)
            {
                if (SavedValue.Object(value, $"{name}.{id}", ignored) is { } o)
                    values[id] = o.DeepClone().AsObject();
            }
        }
    }
}
