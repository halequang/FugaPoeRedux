using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>
/// The two short lines on a preset, made from its patches (PB-2). The PB rules are in docs/product/redesign-additions.md:
/// facts only, and nothing about speed until someone measured it.
/// </summary>
/// <param name="MayHideDangers">Whether one of its patches can hide what kills the player (PB-4).</param>
public sealed record PresetCard(string First, string Second, bool MayHideDangers)
{
    /// <summary>Reported in #71 (Particles, Effects) and #74 (Corpses), see PR-6.</summary>
    private static readonly string[] Dangerous = ["particles", "effects", "corpse"];

    /// <summary>Both lines, for a screen reader.</summary>
    public string Text => Second.Length == 0 ? First : $"{First}. {Second}";

    /// <summary>What a ready preset shows and hides (PB-1).</summary>
    public static PresetCard OfPreset(IReadOnlyCollection<string> ids) =>
        new(T($"Shows: {Words(ids.Where(i => !Hides(i)))}"), HidesDangers(ids) ? T($"{Hidden(ids)}, maybe dangers") : Hidden(ids), HidesDangers(ids));

    /// <summary>The player's own patches, counted (PB-3).</summary>
    public static PresetCard OfOwn(IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0)
            return new(T("Your own choice"), "", false);
        var first = (ids.Count, ids.Count(Hides)) switch
        {
            (1, 0) => T("1 patch on, it hides nothing"),
            (1, _) => T("1 patch on, it hides something"),
            (var on, 0) => T($"{on} patches on, none hides anything"),
            (var on, 1) => T($"{on} patches on, 1 hides something"),
            var (on, hiding) => T($"{on} patches on, {hiding} hide something"),
        };
        // On its own line: in one with the count it would be cut off in a small window.
        return HidesDangers(ids) ? new(first, T("May hide dangers"), true) : new(first, "", false);
    }

    /// <summary>One or two words for what a patch shows or hides, or null for a patch without them.</summary>
    public static Phrase? Word(string patchId) => patchId switch
    {
        "camera" => T("camera"),
        "minimap" => T("map"),
        "color-mods" => T("mod colors"),
        "monster-icons" => T("icons"),
        "monster-hp" => T("life bars"),
        "unique-items" => T("unique items"),
        "atlas-fog" => T("whole Atlas"),
        "environment" => T("weather"),
        "light" => T("light"),
        "shadow" => T("shadows"),
        "post-process" => T("screen filters"),
        "delirium" => T("Delirium fog"),
        "corpse" => T("corpses"),
        "particles" => T("particles"),
        "effects" => T("effects"),
        "mtx" => T("shop effects"),
        "loading-screen" => T("loading screens"),
        "black-screen" => T("the whole world"),
        _ => null,
    };

    private static bool Hides(string id) => id == "black-screen" || MainWindowViewModel.Hiding.Contains(id);

    private static bool HidesDangers(IEnumerable<string> ids) => ids.Any(Dangerous.Contains);

    private static Phrase Hidden(IEnumerable<string> ids) => T($"Hides: {Words(ids.Where(Hides))}");

    private static Phrase Words(IEnumerable<string> ids)
    {
        var words = ids.Select(i => Word(i) ?? Raw(i)).ToList();
        return words.Count == 0 ? T("nothing") : Join(", ", words);
    }
}
