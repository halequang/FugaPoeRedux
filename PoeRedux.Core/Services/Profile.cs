using PoeRedux.Models;
using PoeRedux.Patches;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>
/// A named set of choices for one game: the patches that are on, and the options. It never has a path or anything about
/// the backup (PF-1). The PF rules are in docs/product/requirements.md.
/// </summary>
/// <param name="Name">The name the player gave it. Empty for <paramref name="IsBefore"/>, whose name the window has.</param>
/// <param name="Selected">Ids of the patches that are on.</param>
/// <param name="Options">Options per patch id. One that is not here has its defaults, also when the patch is off.</param>
/// <param name="IsBefore">The choices that a switch replaced and that were in no profile (PF-3).</param>
public sealed record Profile(string Name, IReadOnlySet<string> Selected, IReadOnlyDictionary<string, JsonObject> Options, bool IsBefore = false)
{
    public const int MaxName = 40;

    /// <summary>The choices that <paramref name="settings"/> has now.</summary>
    public static Profile Of(GameSettings settings, string name, bool isBefore = false) =>
        new(name, (settings.Selected ?? []).ToHashSet(StringComparer.Ordinal), Copy(settings.PatchSettings), isBefore);

    /// <summary>Whether <paramref name="settings"/> has the same choices.</summary>
    public bool Matches(GameSettings settings) => Selected.SetEquals(settings.Selected ?? [])
        && Options.Count == settings.PatchSettings.Count
        && Options.All(o => settings.PatchSettings.TryGetValue(o.Key, out var other) && JsonNode.DeepEquals(o.Value, other));

    /// <summary>Puts the choices in place of those in <paramref name="settings"/>. The rest there stays, such as the game file.</summary>
    public void PutInto(GameSettings settings)
    {
        settings.Selected = Selected.ToHashSet(StringComparer.Ordinal);
        settings.PatchSettings.Clear();
        foreach (var (id, options) in Copy(Options))
            settings.PatchSettings[id] = options;
    }

    /// <summary>
    /// Switches <paramref name="settings"/> to this profile. Choices that are in no profile are kept first, in place of
    /// those that an earlier switch kept (PF-3).
    /// </summary>
    /// <returns>Whether choices were kept.</returns>
    public bool SwitchTo(GameSettings settings)
    {
        var nothing = settings.Selected is null or { Count: 0 } && settings.PatchSettings.Count == 0;
        var keep = !nothing && !settings.Profiles.Any(p => p.Matches(settings));
        if (keep)
        {
            settings.Profiles.RemoveAll(p => p.IsBefore);
            settings.Profiles.Insert(0, Of(settings, "", isBefore: true));
        }
        PutInto(settings);
        return keep;
    }

    /// <summary>One line without what a name cannot show, and not too long for the window.</summary>
    public static string CleanName(string name)
    {
        var text = new StringBuilder();
        foreach (var rune in name.EnumerateRunes())
        {
            // Format characters can turn the text after them around.
            if (Rune.IsWhiteSpace(rune))
                text.Append(text.Length > 0 && text[^1] != ' ' ? " " : "");
            else if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format) && text.Length + rune.Utf16SequenceLength <= MaxName)
                text.Append(rune);
        }
        return text.ToString().Trim();
    }

    public static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary><paramref name="name"/>, or with a number when a profile has it already (PF-4).</summary>
    public static string FreeName(string name, IEnumerable<Profile> profiles)
    {
        var taken = profiles.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var free = name;
        for (var i = 2; taken.Contains(free); i++)
            free = $"{name} ({i})";
        return free;
    }

    internal JsonObject ToJson()
    {
        var json = new JsonObject();
        if (IsBefore)
            json["before"] = true;
        else
            json["name"] = Name;
        json["selected"] = new JsonArray([.. Selected.Order(StringComparer.Ordinal).Select(s => (JsonNode?)s)]);
        if (Options.Count > 0)
        {
            var patches = new JsonObject();
            foreach (var (id, options) in Copy(Options).OrderBy(o => o.Key, StringComparer.Ordinal))
                patches[id] = options;
            json["patches"] = patches;
        }
        return json;
    }

    /// <summary>Reads what <see cref="ToJson"/> wrote, or null without a name.</summary>
    internal static Profile? FromJson(JsonObject json, Action<string>? ignored)
    {
        var isBefore = SavedValue.Read<bool>(json["before"], "before", ignored, out var before) && before;
        var name = "";
        if (!isBefore && (!SavedValue.Read<string>(json["name"], "name", ignored, out name) || (name = CleanName(name)).Length == 0))
            return null;
        var options = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var (id, value) in SavedValue.Object(json["patches"], "patches", ignored) ?? [])
        {
            if (SavedValue.Object(value, "patches." + id, ignored) is { } o)
                options[id] = o.DeepClone().AsObject();
        }
        return new(name, SavedValue.Strings(json["selected"], "selected", ignored).ToHashSet(StringComparer.Ordinal), options, isBefore);
    }

    private static Dictionary<string, JsonObject> Copy(IEnumerable<KeyValuePair<string, JsonObject>> options) =>
        options.ToDictionary(o => o.Key, o => o.Value.DeepClone().AsObject(), StringComparer.Ordinal);
}

/// <summary>Why a file is not taken as a profile.</summary>
public enum ProfileProblem
{
    None,
    /// <summary>Not a profile, or larger than one can be (PF-7).</summary>
    NotAProfile,
    /// <summary>A profile of the other game (PF-6).</summary>
    OtherGame,
}

/// <summary>What a file came to, to show before it is kept (PF-5).</summary>
/// <param name="Patches">The patches that are on.</param>
/// <param name="ChangedOptions">How many options differ from the defaults.</param>
/// <param name="LeftOut">Unknown patches and values that are not valid, with their names (PF-6).</param>
public sealed record ProfileImport(ProfileProblem Problem, Profile? Profile, IReadOnlyList<IPatch> Patches, int ChangedOptions, IReadOnlyList<string> LeftOut);

/// <summary>A profile as a file, to give to somebody else.</summary>
public static class ProfileFile
{
    /// <summary>Far more than all choices need. Anything larger is not read (PF-7).</summary>
    public const int MaxBytes = 1 << 20;

    private const string Kind = "profile";

    // A name that is there twice would only throw later, when the value is read.
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    /// <summary>
    /// The text of the file: the patches that are on, and their options. The options of patches that are off do nothing
    /// for the one who gets the file, and stay here.
    /// </summary>
    /// <param name="patches">A fresh catalog of the game. Only what its patches accept is written.</param>
    public static string Write(Profile profile, string name, PoeGame game, IReadOnlyList<IPatch> patches)
    {
        var known = Known(profile, patches, null);
        var json = new Profile(name, known.Selected, known.Options.Where(o => known.Selected.Contains(o.Key)).ToDictionary()).ToJson();
        json.Insert(0, "poeRedux", Kind);
        json.Insert(1, "version", 1);
        json.Insert(2, "game", game.ToString());
        return json.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>At most one byte more than a profile can have, which is enough to refuse the file.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public static byte[] ReadBytes(string path)
    {
        using var file = File.OpenRead(path);
        var bytes = new byte[MaxBytes + 1];
        return bytes[..file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false)];
    }

    /// <summary>Reads a file that anybody can have written: only what the patches of this version accept is taken.</summary>
    /// <param name="patches">A fresh catalog of <paramref name="game"/>.</param>
    public static ProfileImport Read(byte[] bytes, PoeGame game, IReadOnlyList<IPatch> patches)
    {
        static ProfileImport Refused(ProfileProblem problem) => new(problem, null, [], 0, []);
        if (bytes.Length > MaxBytes)
            return Refused(ProfileProblem.NotAProfile);
        JsonObject json;
        try
        {
            using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8); // skips the mark that some editors add
            if (JsonNode.Parse(reader.ReadToEnd(), null, Strict) is not JsonObject root)
                return Refused(ProfileProblem.NotAProfile);
            json = root;
        }
        catch (JsonException)
        {
            return Refused(ProfileProblem.NotAProfile);
        }
        var leftOut = new List<string>();
        if (!SavedValue.Read<string>(json["poeRedux"], "", null, out var kind) || kind != Kind
            || !SavedValue.Read<string>(json["game"], "", null, out var name) || !Enum.GetNames<PoeGame>().Contains(name)
            || Profile.FromJson(json, leftOut.Add) is not { IsBefore: false } profile)
            return Refused(ProfileProblem.NotAProfile);
        if (name != game.ToString())
            return Refused(ProfileProblem.OtherGame);

        foreach (var other in json.Select(p => p.Key).Except(["poeRedux", "version", "game", "name", "selected", "patches", "before"]))
            leftOut.Add(other);
        profile = Known(profile, patches, leftOut.Add);
        return new(ProfileProblem.None, profile, [.. patches.Where(p => profile.Selected.Contains(p.Id))],
            profile.Options.Values.Sum(o => o.Sum(v => v.Value switch { JsonArray a => a.Count, JsonObject b => b.Count, _ => 1 })),
            [.. leftOut.Select(OneLine).Distinct()]);
    }

    // Through the patches themselves, which leave out what they do not know.
    private static Profile Known(Profile profile, IReadOnlyList<IPatch> patches, Action<string>? ignored)
    {
        var settings = new GameSettings();
        profile.PutInto(settings);
        settings.ApplyTo(patches, ignored ?? (_ => { }));
        settings.CaptureFrom(patches, patches.Select(p => p.Id).Where(profile.Selected.Contains));
        return Profile.Of(settings, profile.Name);
    }

    // It is shown in a question, and comes from the file.
    private static string OneLine(string text)
    {
        const int shown = 100;
        var line = new string([.. text.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)]);
        return line.Length > shown ? line[..shown] + "…" : line;
    }
}
