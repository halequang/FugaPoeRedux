namespace PoeRedux.ViewModels;

/// <summary>
/// What a patch changes: <paramref name="Plain"/> says what the player sees and may miss (PN-1), <paramref name="Details"/>
/// which game files change (PN-2).
/// </summary>
public sealed record PatchNote(string Plain, string Details);

/// <summary>
/// The text of each patch, above its settings. The PN rules are in docs/product/requirements.md: a loss is named only
/// when it was seen in the game or reported, with the source beside it, and no gain in speed is claimed until someone
/// measured it. Issue numbers are of the upstream project, Gineticus/PoeRedux, read on 2026-12-22. Every file and value
/// in the details was checked in both games on 18 Nov 2026, the Monster Icons ones on 4 Dec 2026.
/// </summary>
public static class PatchNotes
{
    public static PatchNote For(string patchId) => patchId switch
    {
        "color-mods" => new("Colors the chosen mod lines of maps and waystones by group, so a bad mod stands out.",
            "Recolors chosen map and waystone mod lines in the game's stat descriptions."),
        "monster-hp" => new("Shows a life bar over every monster, also before you hit it.",
            "Gives every monster 1 base life and energy shield in monster.ot, so a life bar shows over each."),
        // Ground missing at a high zoom: #73, a PoE 2 screenshot whose zoom is not given.
        "camera" => new("Starts farther away from your character, and the camera no longer moves by itself, as when a boss enters. At a high zoom, parts of the ground may be missing.",
            "Sets the starting zoom in character.ot and removes the game's own camera moves."),
        "minimap" => new("Shows the whole layout of an area on the map from the start.",
            "Edits the two minimap shaders so the whole map shows from the start."),
        "unique-items" => new("Marks the chosen unique items with an icon and their name on the minimap when they drop.",
            "Adds minimap icons and names to selected unique drops."),
        "monster-icons" => new("Shows bosses, monsters by rarity and chosen objects as icons on the minimap.",
            "Adds minimap icons to bosses, monsters by rarity and chosen objects."),
        "atlas-fog" => new("Removes the fog that covers the Atlas.",
            "Empties the Atlas fog of war shader graph, worldmap_fogofwar.fxgraph."),
        "environment" => new("Removes the fog, rain, clouds and other weather that you choose from every area.",
            "Switches off weather layers in every area's .env file."),
        "light" => new("Removes sun and moon light, the light around your character and reflections.",
            "Switches off light layers in every area's .env file."),
        "shadow" => new("Nothing casts a shadow any more.",
            "Sets shadows_enabled to false in every area's .env file."),
        "post-process" => new("Removes the dark edges of the screen, the blur, and the gray picture at low life or behind a menu.",
            "Switches off filters in the screen shader postprocessuber.hlsl."),
        // Dangers that cannot be seen: #71 (circles, projectiles, runes, volatiles). A missing portal and map effect: #22, #75.
        "particles" => new("Hides sparks, smoke and trails of skills and monsters. Some monster attacks are easier to miss, and a portal or a map effect may be gone. Safe keeps more of the attacks.",
            "Removes particles and trails (.pet, .trl). Shop effects have a separate patch."),
        // Attacks that cannot be seen: #71. Skills that stay visible all the same: #8, after this patch existed;
        // #2 names the same skills from before it, when only particles could be removed.
        "effects" => new("Hides most effects of skills, buffs and monsters; their sounds stay. Some monster attacks are easier to miss, and some skills stay visible all the same. Safe keeps more of the attacks.",
            "Removes skill, buff and monster visuals (.epk, .ao). Delirium fog has its own patch."),
        "mtx" => new("Hides the effects of items and skills bought in the shop. Portals, waypoints and the map device look as usual.",
            "Empties shop effects under metadata/effects/microtransactions except the kept folders."),
        "corpse" => new("Bodies disappear about a second after a monster dies. A monster that is revived shows again.",
            "Stops drawing a monster a second after it dies; a revived monster shows again."),
        "delirium" => new("Removes the fog and ash of Delirium.",
            "Replaces the Delirium fog and ash with empty objects."),
        "loading-screen" => new("Shows no picture, tip or area name while an area loads.",
            "Hides every element of the loading screen layouts."),
        // A black world is what it is for: play-check.md, round 7.
        "black-screen" => new("Turns the world black. Only for tests: the game cannot be played like this.",
            "Strips effects, materials and shaders across the game files."),
        _ => new("", ""),
    };
}
