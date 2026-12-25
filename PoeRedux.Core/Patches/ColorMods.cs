using LibBundle3.Nodes;
using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Patches.ModColors;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PoeRedux.Patches;

/// <summary>
/// Colors the text of chosen mod lines in the stat description files. Each line belongs to a group, and the
/// group's color is the one written.
/// </summary>
public class ColorMods : IPatch, IPatchSettings, IGameChoices
{
    private static readonly Regex OurMarkup = new(@"<rgb\(\d+,\d+,\d+\)>\{\{(.*?)\}\}", RegexOptions.Compiled);

    private readonly string _directory;
    private readonly Dictionary<string, ModColorDefault> _defaults;

    public ColorMods(PoeGame game)
    {
        Game = game;
        _directory = game == PoeGame.PoE2 ? "data/statdescriptions" : "metadata/statdescriptions";
        _defaults = ModColorDefaults.For(game).ToDictionary(d => d.Key, StringComparer.Ordinal);
        ResetSettings();
    }

    public string Id => "color-mods";
    public string Name => "Color Mods";
    public string Description => "Colors map mods by group";

    public PoeGame Game { get; }

    public Task<IReadOnlyList<ModLine>> ReadCatalogAsync(string path) => ModLineCatalog.ReadAsync(path, Game);

    public List<ModColorGroup> Groups { get; } = ModColorGroup.CreateDefaults();

    /// <summary>Defaults and saved overrides, available even when Apply runs before the editor opens.</summary>
    public Dictionary<string, ModLineChoice> Choices { get; } = new(StringComparer.Ordinal);

    public bool NothingChosen => !Choices.Values.Any(c => c.Enabled);

    public ModLineChoice ChoiceFor(string key) => Choices.TryGetValue(key, out var choice) ? choice : DefaultChoice(key);

    public ModLineChoice DefaultChoice(string key) =>
        _defaults.TryGetValue(key, out var d) ? new ModLineChoice(true, d.Group) : new ModLineChoice(false, ModColorDefaults.Neutral);

    public void Collect(DirectoryNode root, PatchPlan plan)
    {
        Search = null;
        var colors = Groups.ToDictionary(g => g.Id, g => g.Color.Markup, StringComparer.Ordinal);
        var chosen = Choices
            .Where(c => colors.ContainsKey(c.Value.Group))
            .ToDictionary(c => c.Key, c => c.Value.Enabled ? colors[c.Value.Group] : null, StringComparer.Ordinal);
        if (!chosen.Values.Any(c => c is not null))
            return;

        var transform = Utf16.Edit(text => Recolor(text, chosen));
        var search = new ChoiceSearch(chosen.Where(c => c.Value is not null).Select(c => c.Key));
        foreach (var file in GameTree.FindFiles(GameTree.FindDirectory(root, _directory), ".csd"))
        {
            plan.Add(file, transform);
            plan.Look(file, KeysIn, search);
            Search = search;
        }
    }

    /// <summary>The colored lines of the last run. Null when nothing is colored, or the game has no descriptions where they should be.</summary>
    public ChoiceSearch? Search { get; private set; }
    public ChoiceMemory Memory { get; } = new();

    /// <summary>Which lines the game had when its list was read. It is no option: a Reset keeps it.</summary>
    public LineMemory Listed { get; } = new();

    public bool IsDefaultChoice(string choice) => _defaults.ContainsKey(choice);

    /// <summary>Colored lines that the game no longer has.</summary>
    public IEnumerable<string> GoneLines => Memory.Gone.Where(k => ChoiceFor(k).Enabled);

    /// <summary>Stops coloring a line that is gone.</summary>
    public void Remove(string key)
    {
        if (_defaults.ContainsKey(key))
            Choices[key] = ChoiceFor(key) with { Enabled = false };
        else
            Choices.Remove(key);
    }

    // The keys of a file's descriptions, found as Recolor finds them.
    private static List<string> KeysIn(byte[] content)
    {
        var keys = new List<string>();
        var text = Encoding.Unicode.GetString(content).AsSpan();
        var isStats = false;
        foreach (var range in text.Split("\r\n"))
        {
            var line = text[range];
            if (line.StartsWith("description", StringComparison.Ordinal))
            {
                isStats = true;
                continue;
            }
            if (isStats && line.IndexOf(' ') is >= 0 and var space)
            {
                var rest = line[(space + 1)..];
                keys.Add((rest.IndexOf(' ') is >= 0 and var end ? rest[..end] : rest).ToString());
            }
            isStats = false;
        }
        return keys;
    }

    private enum ReadState
    {
        SeekingDescription,
        ReadingStatName,
        ReadingLineCount,
        Recoloring,
    }

    // A "description" line starts a block. The next line lists its stats, and the first one decides the color.
    // Then, for each language, a line with a count n is followed by n lines of text, which get the color.
    // A null color means the line is chosen but off: color written by an earlier apply is taken off.
    private static string Recolor(string text, Dictionary<string, string?> colors)
    {
        string[] lines = text.Split("\r\n");
        var state = ReadState.SeekingDescription;
        string? color = null;
        int linesLeft = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];

            if (line.StartsWith("description"))
            {
                state = ReadState.ReadingStatName;
                continue;
            }

            switch (state)
            {
                case ReadState.ReadingStatName:
                    string[] words = line.Split(' ');
                    if (words.Length >= 2 && colors.TryGetValue(words[1], out color))
                        state = ReadState.ReadingLineCount;
                    else
                    {
                        state = ReadState.SeekingDescription;
                    }
                    break;

                case ReadState.ReadingLineCount:
                    // Lines that are not a number, such as lang "Russian", are skipped.
                    if (int.TryParse(line.Replace("\t", "").Split(' ')[0], out int count))
                    {
                        linesLeft = count;
                        state = count > 0 ? ReadState.Recoloring : ReadState.ReadingLineCount;
                    }
                    break;

                case ReadState.Recoloring:
                    lines[i] = RecolorLine(line, color);
                    if (--linesLeft == 0)
                        state = ReadState.ReadingLineCount;
                    break;
            }
        }

        return string.Join("\r\n", lines);
    }

    // With a color: "text" becomes "<color>{{text}}", and an existing <...> style is swapped for the color.
    // Without one: <rgb(...)>{{text}} becomes text again. The game's own stat descriptions use named styles
    // such as <enchanted>, never rgb, so only markup this patch wrote is taken off.
    private static string RecolorLine(string line, string? color)
    {
        if (color is null)
            return OurMarkup.Replace(line, m => m.Groups[1].Value);

        if (line.Contains('<'))
            return Regex.Replace(line, "<.*?>", _ => $"<{color}>");

        return Regex.Replace(line, "\".*?\"", m => $"\"<{color}>{{{{{m.Value.Replace("\"", "")}}}}}\"");
    }

    public JsonObject? SaveSettings()
    {
        var groups = new JsonObject();
        foreach (var group in Groups.Where(g => g.Color != g.DefaultColor))
            groups[group.Id] = group.Color.Hex;

        var lines = new JsonObject();
        foreach (var (key, choice) in Choices.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            if (choice != DefaultChoice(key))
                lines[key] = new JsonObject { ["on"] = choice.Enabled, ["group"] = choice.Group };
        }

        if (groups.Count == 0 && lines.Count == 0)
            return null;
        var settings = new JsonObject();
        if (groups.Count > 0)
            settings["groups"] = groups;
        if (lines.Count > 0)
            settings["lines"] = lines;
        return settings;
    }

    public void LoadSettings(JsonObject settings, Action<string>? ignored = null)
    {
        ResetSettings();
        if (SavedValue.Object(settings["groups"], "groups", ignored) is { } groups)
        {
            foreach (var group in Groups)
            {
                if (SavedValue.Read<string>(groups[group.Id], "groups." + group.Id, ignored, out var hex, h => Rgb.TryParse(h, out _)) && Rgb.TryParse(hex, out var rgb))
                    group.Color = rgb;
            }
        }
        if (SavedValue.Object(settings["lines"], "lines", ignored) is { } lines)
        {
            var groupIds = Groups.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var (key, node) in lines)
            {
                var name = "lines." + key;
                if (SavedValue.Object(node, name, ignored) is not { } entry)
                    continue;
                var current = DefaultChoice(key);
                var enabled = SavedValue.Read<bool>(entry["on"], name + ".on", ignored, out var b) ? b : current.Enabled;
                var group = SavedValue.Read<string>(entry["group"], name + ".group", ignored, out var id, groupIds.Contains) ? id : current.Group;
                Choices[key] = new ModLineChoice(enabled, group);
            }
        }
    }

    public void ResetSettings()
    {
        foreach (var group in Groups)
            group.Color = group.DefaultColor;
        Choices.Clear();
        foreach (var key in _defaults.Keys)
            Choices[key] = DefaultChoice(key);
    }
}
