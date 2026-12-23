using LibBundle3.Nodes;
using System.Text.Json.Nodes;

namespace PoeRedux.Patches;

public interface IPatch
{
    /// <summary>Stable key for saved settings. Never shown and never changed once released.</summary>
    string Id { get; }

    string Name { get; }
    string Description { get; }

    /// <summary>Not for normal play: "All on" leaves the patch out, and the user turns it on by itself.</summary>
    bool Experimental => false;

    /// <summary>The user's options leave nothing to do, such as no switch on. A run then changes nothing for this patch.</summary>
    bool NothingChosen => false;

    /// <summary>
    /// Adds the files this patch changes to <paramref name="plan"/>. Called once per run with a fresh tree.
    /// The transforms run later on worker threads, so they must not change shared state. A transform that finds
    /// nothing to change returns null: when all of a patch's do, the run reports that it found nothing.
    /// </summary>
    void Collect(DirectoryNode root, PatchPlan plan);
}

/// <summary>A patch with options the user can change.</summary>
public interface IPatchSettings
{
    /// <summary>The options that differ from the defaults, or null when none do.</summary>
    JsonObject? SaveSettings();

    /// <summary>The options that make a difference in the game, for telling whether they are applied.</summary>
    JsonObject? SettingsInUse() => SaveSettings();

    /// <summary>Applies options saved by <see cref="SaveSettings"/>. Unknown or invalid values are ignored.</summary>
    /// <param name="ignored">Gets the name and value of each one that was.</param>
    void LoadSettings(JsonObject settings, Action<string>? ignored = null);

    /// <summary>Puts every option back to its default.</summary>
    void ResetSettings();
}
