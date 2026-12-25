using PoeRedux.Models;
using PoeRedux.Patches;
using System.Text;
using System.Text.RegularExpressions;

namespace PoeRedux.Services;

/// <summary>
/// The text a player can add to an issue: what ran, with what choices, and the newest log. It is only made here, never
/// sent. The RP rules are in docs/product/requirements.md.
/// </summary>
/// <param name="Patches">The patches that are on.</param>
/// <param name="Says">What the app tells the player now.</param>
/// <param name="GameError">The error of the game that the player typed, or null (NF-7).</param>
/// <param name="Answer">What the app said about it, or null when it was not asked.</param>
/// <param name="Log">The log that the player chose in place of the newest, or null (LW-5).</param>
public sealed partial record ProblemReport(PoeGame Game, string GamePath, IReadOnlyList<IPatch> Patches, int PatchedFiles, int LostFiles, string Says,
    string? GameError = null, string? Answer = null, string? Log = null)
{
    /// <summary>Longer logs are cut in the middle (RP-5): the start says what ran, the end how it ended.</summary>
    public const int MaxLogLines = 200;

    public override string ToString() => ToString(Private.UserNames);

    internal string ToString(IReadOnlyList<string> userNames)
    {
        var text = new StringBuilder();
        text.AppendLine($"PoE Redux {GitHubUpdateChecker.GetCurrentVersion()}, {System.Environment.OSVersion.VersionString}");
        text.AppendLine($"Game: {Game}, {Launcher(GamePath) ?? "launcher not known"}, {(GamePath.Length > 0 ? GamePath : "no game file chosen")}");
        text.AppendLine($"Renderer: {GameGraphics.Renderer(Game)}");
        text.AppendLine($"Graphics card: {GameGraphics.Cards()}");
        text.AppendLine($"Free space on the drive of the game: {GameGraphics.Room(GamePath)}");
        text.AppendLine($"Patched files: {PatchedFiles}{(LostFiles > 0 ? $", and {LostFiles} without a backup" : "")}");
        text.AppendLine($"The app says: {Says}");
        if (!string.IsNullOrWhiteSpace(GameError))
        {
            text.AppendLine().AppendLine("The game's error, as the player typed it:").AppendLine("```");
            foreach (var line in Cut(GameError.Trim().ReplaceLineEndings("\n").Split('\n')))
                text.AppendLine(line);
            text.AppendLine("```");
            if (Answer is not null)
                text.AppendLine($"The app says about it: {Answer}");
        }
        text.AppendLine();
        text.AppendLine(Patches.Count == 0 ? "Patches that are on: none" : "Patches that are on, with the options that differ from the defaults:");
        foreach (var patch in Patches)
            text.AppendLine($"- {patch.Id}{((patch as IPatchSettings)?.SaveSettings() is { } options ? " " + options.ToJsonString() : "")}");
        var logs = Log is null ? RunLog.ForReport(Game) : RunLog.Read(Log) is { } chosen ? [(Log, chosen)] : [];
        if (Log is not null)
            text.AppendLine().AppendLine($"The player chose the log below. Everything above is from now, and about {Game}.");
        if (logs.Count == 0 && Log is not null)
            text.AppendLine($"The log {Log} cannot be read.");
        else if (logs.Count == 0)
            text.AppendLine().AppendLine($"There is no log of an Apply or Restore of {Game}.");
        foreach (var (name, lines) in logs)
        {
            // A code block, so that an issue shows the lines as they are.
            text.AppendLine().AppendLine($"Log: {name}").AppendLine("```");
            foreach (var line in Cut(lines))
                text.AppendLine(line);
            text.AppendLine("```");
        }
        return new Private([GamePath, .. PathsIn(logs.SelectMany(l => l.Lines))], userNames).Hide(text.ToString());
    }

    /// <summary>A log as the window shows it: without the names that a report leaves out too (LW-4).</summary>
    public static string Shown(IReadOnlyList<string> log, IEnumerable<string> gamePaths) => Shown(log, gamePaths, Private.UserNames);

    internal static string Shown(IReadOnlyList<string> log, IEnumerable<string> gamePaths, IReadOnlyList<string> userNames) =>
        new Private([.. gamePaths, .. PathsIn(log)], userNames).Hide(string.Join(System.Environment.NewLine, log));

    // The log can be of a run from before the game was moved, and one of Remove has every install.
    private static IEnumerable<string> PathsIn(IEnumerable<string> log) =>
        log.Select(l => LogFile().Match(l)).Where(m => m.Success).Select(m => m.Groups["path"].Value.Trim());

    [GeneratedRegex(@"^[\d:.]+ (?:file: (?!https?:)(?<path>.+)|install: PoE\d (?<path>.+), \d+ files)$")]
    private static partial Regex LogFile();

    private static IEnumerable<string> Cut(IReadOnlyList<string> lines)
    {
        const int half = MaxLogLines / 2;
        return lines.Count <= MaxLogLines ? lines
            : [.. lines.Take(half), $"… {lines.Count - 2 * half} lines left out …", .. lines.TakeLast(half)];
    }

    /// <summary>The launcher by what it leaves around the game file, or null.</summary>
    internal static string? Launcher(string gamePath)
    {
        if (gamePath.EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase))
            return "standalone";
        if (gamePath.Replace('\\', '/').Contains("/steamapps/", StringComparison.OrdinalIgnoreCase))
            return "Steam";
        return gamePath.Length > 0 && Directory.Exists(Path.Combine(Private.GameFolder(gamePath), ".egstore")) ? "Epic" : null;
    }

    /// <summary>What a report must not show: where the game is, and who uses this PC (RP-3).</summary>
    internal sealed partial class Private(IReadOnlyList<string> gamePaths, IReadOnlyList<string> userNames)
    {
        public static IReadOnlyList<string> UserNames =>
        [
            System.Environment.UserName,
            // The folder keeps its name when the account is renamed.
            Path.GetFileName(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile)),
        ];

        public static string GameFolder(string gamePath) => new FoundInstall(PoeGame.PoE1, "", gamePath).Folder;

        // The name of any user, also a short one such as ANNSMI~1. An error text can go on after the path.
        [GeneratedRegex("""(?<=[\\/](?:Users|Documents and Settings)[\\/]+)[^\\/:*?"'<>|\r\n]+""", RegexOptions.IgnoreCase)]
        private static partial Regex UserFolder();

        public string Hide(string text)
        {
            foreach (var above in gamePaths.Distinct(StringComparer.OrdinalIgnoreCase).Select(Above).OfType<string[]>()
                .Where(a => a.Length > 0).OrderByDescending(a => a.Length))
            {
                // As a path, with '/', and as JSON writes it.
                foreach (var separator in new[] { "\\\\", "\\", "/" })
                    text = text.Replace(string.Join(separator, above) + separator, "…" + separator, StringComparison.OrdinalIgnoreCase);
            }
            text = UserFolder().Replace(text, "<user>");
            foreach (var name in userNames.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length))
            {
                // Whole words only: the name "Al" is not in "Alva".
                text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", "<user>",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            return text;
        }

        // The parts of the path above the game's own folder.
        private static string[]? Above(string gamePath)
        {
            if (gamePath.Length == 0 || Path.GetDirectoryName(gamePath) is not { Length: > 0 }
                || GameFolder(gamePath) is not { Length: > 0 } folder || Path.GetDirectoryName(folder) is not { Length: > 0 } above)
                return null;
            var parts = above.Split(['\\', '/']);
            while (parts.Length > 0 && parts[^1].Length == 0)
                parts = parts[..^1];
            return parts;
        }
    }
}
