using Microsoft.Win32;
using PoeRedux.Models;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PoeRedux.Services;

/// <summary>An installed game, as its launcher describes it. <paramref name="Path"/> is the game file.</summary>
public sealed record FoundInstall(PoeGame Game, string Launcher, string Path)
{
    /// <summary>The game's folder: the file's own, or the one above Bundles2.</summary>
    public string Folder
    {
        get
        {
            var folder = System.IO.Path.GetDirectoryName(Path)!;
            return System.IO.Path.GetFileName(folder) == GameFinder.BundleFolder ? System.IO.Path.GetDirectoryName(folder)! : folder;
        }
    }
}

/// <summary>What a search found.</summary>
/// <param name="LikelyFolder">Where games of a launcher are, to start browsing in, or null when no launcher is there.</param>
/// <param name="Notes">What was not there or could not be read, for the log.</param>
/// <param name="HasErrors">Something was there and could not be read.</param>
public sealed record FoundGames(IReadOnlyList<FoundInstall> Installs, string? LikelyFolder, IReadOnlyList<string> Notes, bool HasErrors);

/// <summary>The part of the Windows registry that <see cref="GameFinder"/> reads. Keys start with HKCU or HKLM.</summary>
public interface IRegistryReader
{
    string? Read(string key, string value);
    IReadOnlyList<string> SubKeys(string key);
}

/// <summary>
/// Finds installed games in what Steam, Epic and the standalone installer wrote about themselves. It only reads, and
/// never scans a drive.
/// </summary>
/// <param name="programData">Where Epic keeps its manifests, or empty.</param>
/// <param name="programFiles">Where the standalone client goes by default, or empty.</param>
public sealed class GameFinder(IRegistryReader registry, string programData, string programFiles)
{
    internal const string BundleFolder = "Bundles2";
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>The finder the window uses, or null to never search.</summary>
    public static GameFinder? Current { get; set; } = OperatingSystem.IsWindows()
        ? new GameFinder(new WindowsRegistry(),
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.CommonApplicationData),
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFilesX86))
        : null;

    /// <summary>How long a search may take. A launcher that is not done by then, as with a sleeping network drive, is left out.</summary>
    public TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(5);

    // What one launcher has. Each has its own, so that one that hangs cannot disturb the others.
    private sealed class Search
    {
        public List<FoundInstall> Installs { get; } = [];
        public List<string> Notes { get; } = [];
        public string? Folder { get; set; }
        public bool HasErrors { get; set; }

        /// <summary>Runs one step. What cannot be read is noted, and the other steps go on.</summary>
        public void Try(string what, Action step)
        {
            try
            {
                step();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
                or JsonException or ArgumentException or NotSupportedException or InvalidOperationException)
            {
                HasErrors = true;
                Notes.Add($"{what}: {e.Message}");
            }
        }
    }

    public async Task<FoundGames> FindAsync()
    {
        // Steam and Epic first: the uninstall list may name their games again.
        var launchers = new (string Name, Action<Search> Look)[] { ("Steam", Steam), ("Epic", Epic), ("Standalone", Standalone) };
        var running = launchers.Select(l => Task.Run(() =>
        {
            var search = new Search();
            search.Try(l.Name, () => l.Look(search));
            return search;
        })).ToArray();
        await Task.WhenAny(Task.WhenAll(running), Task.Delay(Limit)).ConfigureAwait(false);

        var installs = new List<FoundInstall>();
        var notes = new List<string>();
        var errors = false;
        string? folder = null;
        for (var i = 0; i < running.Length; i++)
        {
            if (!running[i].IsCompletedSuccessfully)
            {
                errors = true;
                notes.Add($"{launchers[i].Name}: gave up after {Limit.TotalSeconds:0.#} seconds");
                continue;
            }
            var search = running[i].Result;
            installs.AddRange(search.Installs.Where(f => !installs.Any(other => Same(other.Path, f.Path))));
            notes.AddRange(search.Notes);
            errors |= search.HasErrors;
            folder ??= search.Folder;
        }
        return new FoundGames(installs, folder, notes, errors);
    }

    // The app ids are those of the games' store pages.
    private static readonly (PoeGame Game, string AppId, string Folder)[] SteamGames =
        [(PoeGame.PoE1, "238960", "Path of Exile"), (PoeGame.PoE2, "2694490", "Path of Exile 2")];

    /// <summary>
    /// The link that asks Steam to start the game, without options (LN-2, LN-3), or null when Steam would not start this
    /// install: its own list of the game must name this folder, so a copy or another launcher's install gets none.
    /// </summary>
    public static string? SteamLink(PoeGame game, string gamePath)
    {
        try
        {
            var folder = new FoundInstall(game, "Steam", Path.GetFullPath(gamePath)).Folder;
            if (Path.GetDirectoryName(folder) is not { } common || !Same(Path.GetFileName(common), "common") || Path.GetDirectoryName(common) is not { } apps)
                return null;
            var (_, id, defaultFolder) = SteamGames.Single(g => g.Game == game);
            var manifest = Path.Combine(apps, $"appmanifest_{id}.acf");
            return File.Exists(manifest) && Same(Values(File.ReadAllText(manifest), "installdir").FirstOrDefault() ?? defaultFolder, Path.GetFileName(folder))
                ? "steam://rungameid/" + id : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null; // only a button less
        }
    }

    private void Steam(Search search)
    {
        var steam = registry.Read(@"HKCU\SOFTWARE\Valve\Steam", "SteamPath")
            ?? registry.Read(@"HKLM\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        if (string.IsNullOrWhiteSpace(steam))
        {
            search.Notes.Add("Steam: not installed");
            return;
        }

        var libraries = new List<string>();
        var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        search.Try(list, () => libraries.AddRange(Values(File.ReadAllText(list), "path")));
        // Last, because the list has the same folder in its proper case.
        libraries.Add(steam);

        foreach (var library in libraries)
        {
            var apps = Path.Combine(library, "steamapps");
            foreach (var (game, id, defaultFolder) in SteamGames)
            {
                // Steam removes the manifest with the game, so without one a folder is only a leftover.
                var manifest = Path.Combine(apps, $"appmanifest_{id}.acf");
                search.Try(manifest, () =>
                {
                    if (!File.Exists(manifest))
                        return;
                    var folder = Values(File.ReadAllText(manifest), "installdir").FirstOrDefault() ?? defaultFolder;
                    Add(search, game, "Steam", Path.Combine(apps, "common", folder), preferGgpk: false);
                });
            }
            if (search.Folder is null && Path.Combine(apps, "common") is var common && Directory.Exists(common))
                search.Folder = common;
        }
    }

    private void Epic(Search search)
    {
        var folder = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (programData.Length == 0 || !Directory.Exists(folder))
        {
            search.Notes.Add("Epic: not installed");
            return;
        }
        foreach (var file in Directory.GetFiles(folder, "*.item").Order(StringComparer.Ordinal))
        {
            search.Try(file, () =>
            {
                if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject item
                    && GameByName(Text(item["DisplayName"])) is { } game && Text(item["InstallLocation"]) is { Length: > 0 } install)
                    Add(search, game, "Epic", install, preferGgpk: false);
            });
        }

        static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private void Standalone(Search search)
    {
        var found = false;
        foreach (var (game, _, name) in SteamGames)
        {
            var key = @"HKCU\SOFTWARE\GrindingGearGames\" + name;
            search.Try(key, () => found |= AddKey(key, game));
        }
        // A second place, for an installer that did not write its own key.
        foreach (var root in new[] { @"HKLM\" + Uninstall, @"HKLM\" + Uninstall.Replace(@"SOFTWARE\", @"SOFTWARE\WOW6432Node\"), @"HKCU\" + Uninstall })
        {
            search.Try(root, () =>
            {
                foreach (var name in registry.SubKeys(root))
                {
                    // Steam lists its games here too, which helps when its own files cannot be read.
                    var launcher = name.StartsWith("Steam App ", StringComparison.OrdinalIgnoreCase) ? "Steam" : "Standalone";
                    var key = root + @"\" + name;
                    search.Try(key, () =>
                    {
                        if (GameByName(registry.Read(key, "DisplayName")) is { } game)
                            found |= AddKey(key, game, launcher);
                    });
                }
            });
        }
        if (!found)
            search.Notes.Add("Standalone: not installed");
        if (programFiles.Length > 0 && Path.Combine(programFiles, "Grinding Gear Games") is var folder && Directory.Exists(folder))
            search.Folder ??= folder;

        bool AddKey(string key, PoeGame game, string launcher = "Standalone")
        {
            if (registry.Read(key, "InstallLocation") is not { } install || string.IsNullOrWhiteSpace(install))
                return false;
            Add(search, game, launcher, install, preferGgpk: launcher == "Standalone");
            return true;
        }
    }

    // A standalone install may have only the index as well.
    private static void Add(Search search, PoeGame game, string launcher, string folder, bool preferGgpk)
    {
        folder = Path.GetFullPath(folder.Trim().Trim('"'));
        var index = Path.Combine(folder, BundleFolder, "_.index.bin");
        var ggpk = Path.Combine(folder, "Content.ggpk");
        var file = (preferGgpk ? new[] { ggpk, index } : [index, ggpk]).FirstOrDefault(File.Exists);
        if (file is null)
        {
            search.Notes.Add($"{launcher}: no game file in {folder}");
            if (Directory.Exists(folder))
                search.Folder ??= folder;
            return;
        }
        if (!search.Installs.Any(f => Same(f.Path, file)))
            search.Installs.Add(new FoundInstall(game, launcher, file));
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static PoeGame? GameByName(string? name) =>
        name is null || !name.StartsWith("Path of Exile", StringComparison.OrdinalIgnoreCase) ? null
        : name.StartsWith("Path of Exile 2", StringComparison.OrdinalIgnoreCase) ? PoeGame.PoE2
        : PoeGame.PoE1;

    /// <summary>The values of a key in Steam's text format, where each line is "key" "value" and \ is written \\.</summary>
    private static IEnumerable<string> Values(string text, string key) =>
        Regex.Matches(text, $"\"{key}\"[ \\t]+\"((?:[^\"\\\\\\r\\n]|\\\\.)*)\"", RegexOptions.IgnoreCase)
            .Select(m => Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1"))
            .Where(v => v.Length > 0);

    [SupportedOSPlatform("windows")]
    private sealed class WindowsRegistry : IRegistryReader
    {
        public string? Read(string key, string value)
        {
            using var opened = Open(key);
            return opened?.GetValue(value) as string;
        }

        public IReadOnlyList<string> SubKeys(string key)
        {
            using var opened = Open(key);
            return opened?.GetSubKeyNames() ?? [];
        }

        private static RegistryKey? Open(string key) =>
            (key.StartsWith(@"HKCU\", StringComparison.Ordinal) ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(key[5..]);
    }
}
