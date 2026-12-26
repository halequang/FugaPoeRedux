using PoeRedux.Models;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux;

/// <summary>What the exe was started with. The QA rules are in docs/product/parts.</summary>
public static class StartArguments
{
    public const string Apply = "--apply";

    public static readonly Phrase Usage = T("PoeRedux does not know what to do with this. Nothing was changed.\n\nPoeRedux.exe opens the window.\n"
        + "PoeRedux.exe --apply poe1 applies your saved patches to Path of Exile 1.\nPoeRedux.exe --apply poe2 applies them to Path of Exile 2.");

    /// <summary>The folder of <c>--data</c>, which only a Debug build knows: its shortcuts must not reach the player's own game.</summary>
    public static string? DataFolder { get; set; }

    /// <summary>The arguments that open the main window.</summary>
    public static string ToOpen => DataFolder is { } folder ? $"--data \"{folder}\"" : "";

    /// <summary>The arguments that apply the saved patches of <paramref name="game"/>.</summary>
    public static string ApplyTo(PoeGame game) => $"{ToOpen} {Apply} {(game == PoeGame.PoE1 ? "poe1" : "poe2")}".TrimStart();

    /// <summary>Whether the app knows <paramref name="args"/> (QA-1).</summary>
    /// <param name="apply">The game to apply the saved patches to, or null to open the window.</param>
    public static bool TryRead(IReadOnlyList<string> args, out PoeGame? apply)
    {
        apply = null;
        if (args.Count == 0 || args is [AppUpdater.UpdatedArgument])
            return true;
        if (args is not [Apply, var name])
            return false;
        apply = name.ToLowerInvariant() switch { "poe1" => PoeGame.PoE1, "poe2" => PoeGame.PoE2, _ => null };
        return apply is not null;
    }
}
