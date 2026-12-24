using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Patches;

/// <summary>What a folder shows, in the order the panels list it.</summary>
public enum FolderGroup
{
    Bosses,
    Monsters,
    Ground,
    Portals,
    Leagues,
    Skills,
    Surroundings,

    /// <summary>Everything else, and every folder that is not in the table.</summary>
    Other,
}

/// <param name="Name">What players call it, or null when only its path is known.</param>
public sealed record FolderName(FolderGroup Group, string? Name);

/// <summary>
/// Groups and plain names for the folders of the built-in lists. The FN rules are in docs/product/requirements.md.
/// Only the panels use it: it changes neither the settings nor what is patched.
/// </summary>
/// <remarks>
/// A name goes in only when the name of the folder leaves no doubt, or when someone saw the effect in the game; the
/// second kind gets a comment with who, when and in which game. All names here are of the first kind (2026-12-23).
/// Names that only the developers of the game use, such as orion or adjudicator, are left out.
/// </remarks>
public static class FolderNames
{
    private const string Spells = "metadata/effects/spells/";
    private const string Cast = Spells + "monsters_effects/";
    private const string Places = "metadata/effects/environment/";
    private const string Beings = "metadata/monsters/";
    private const string MonsterParticles = "metadata/particles/monster_effects/";
    private const string PlaceParticles = "metadata/particles/enviro_effects/";
    private const string Shop = "metadata/effects/microtransactions/";

    private static readonly FolderName Unknown = new(FolderGroup.Other, null);

    private static readonly Dictionary<string, FolderName> Table = Build(
        (FolderGroup.Bosses,
        [
            (Cast + "atlasofworldsbosses", "Atlas bosses"),
            (MonsterParticles + "atlasofworldsbosses/chimera", "Chimera"),
            (Beings + "atlasbosses", "Atlas bosses"),
            (Places + "atlasexiles", null),
            (Cast + "atlasexiles/adjudicator", null),
            (Cast + "atlasexiles/orion", null),
            (MonsterParticles + "atlasexiles/adjudicator", null),
            (MonsterParticles + "atlasexiles/orion", null),
            (Beings + "atlasexiles/arenamechanics", null),
            (Beings + "atlasexiles/orionarenaobjects", null),
            (Cast + "league_abyss/kulemak", "Kulemak"),
            (Cast + "league_abyss/doomboss", null),
            (Cast + "league_abyss/consumeboss", null),
            (Cast + "league_abyss/abyss_lich", "Abyss lich"),
            (Cast + "league_abyss/abyss_lich_2", "Abyss lich"),
            (Cast + "league_abyss/abyss_lich_3", "Abyss lich"),
            (Cast + "breach/breachoverseerboss", "Breach overseer"),
            (Cast + "breach/boss_death", "Breach boss: death"),
            (Cast + "breach/boss_escape", "Breach boss: escape"),
            (Cast + "breach/boss_hand_fx", "Breach boss: hands"),
            (Cast + "breach/tulandashboss", null),
            (Cast + "breach/wildbreachboss", null),
            (Cast + "league_delirium/kosis", "Kosis"),
            (Cast + "league_delirium/tangmazu", "Tangmazu"),
            (Beings + "deliriumtangmazu", "Tangmazu"),
            (Cast + "league_incursion/warden_boss", null),
            (Cast + "league_ultimatum/trialmaster_boss", "Trialmaster"),
            (Beings + "trialmaster", "Trialmaster"),
            (Cast + "league_affliction/affliction_boss_final", "Affliction: final boss"),
            (Cast + "league_affliction/affliction_phys_boss", null),
            (MonsterParticles + "league_affliction/affliction_boss_final", "Affliction: final boss"),
            (MonsterParticles + "league_affliction/affliction_phys_boss", null),
            (Beings + "leagueaffliction/demons/finalbossdeathzones", "Affliction: death zones of the final boss"),
            (Beings + "leagueazmeri/fallengods", null),
            (Beings + "leagueazmeri/specialcorpses/demonboss", null),
            (Beings + "leagueazmeri/voodookingboss", "Voodoo King"),
            (Beings + "voodookingboss", "Voodoo King"),
            (Cast + "league_deepwater/crabminiboss", "Deepwater: crab"),
            (Cast + "league_deepwater/deepwaterboss", "Deepwater: boss"),
            (Beings + "leaguedeepwater/crabminiboss", "Deepwater: crab"),
            (Beings + "leaguedeepwater/deepwaterboss", "Deepwater: boss"),
            (Beings + "leagueexpedition/apparitionboss", null),
            (Beings + "leagueexpedition/olroth", "Olroth"),
            (Beings + "leagueexpedition/reaperboss", null),
            (Cast + "league_faridun/varashta", "Varashta"),
            (Cast + "leagueharvest/monster_plants/bulb/boss", null),
            (Cast + "leagueharvest/monster_plants/scale/boss", null),
            (Cast + "leagueharvest/monster_plants/thorn/boss", null),
            (Cast + "league_heist/bosses", "Heist bosses"),
            (Cast + "league_necropolis/lyciaboss", "Lycia"),
        ]),
        (FolderGroup.Monsters,
        [
            (Spells + "monsters_effects", "Everything monsters cast"),
            (Beings + "monstermods", "Monster modifiers"),
            ("metadata/particles/monster_effects", "All particles of monsters"),
            (Cast + "monster_mods", "Monster modifiers"),
            (MonsterParticles + "monster_mods", "Monster modifiers"),
            (MonsterParticles + "nemesis_mods", "Nemesis modifiers"),
            (Cast + "archnemesis_four", "Archnemesis"),
            (Cast + "league_archnemesis", "Archnemesis"),
            (Cast + "league_affliction/affliction_mods", "Affliction modifiers"),
            (MonsterParticles + "league_affliction/affliction_mods", "Affliction modifiers"),
            (Cast + "aura", "Monster auras"),
            (Cast + "aura_2013", "Monster auras"),
            (MonsterParticles + "league_bestiary/mods_skills/auras/bestiary_emblem.pet", null),
            (Cast + "rare_explode", "Explosion of rare monsters"),
            (MonsterParticles + "rare_explode", "Explosion of rare monsters"),
            (MonsterParticles + "league_3_9_0/skills/volatile", "Volatiles"),
            (MonsterParticles + "act4/revenant", "Revenants"),
            (Cast + "atlasexiles/adjudicatormonsters", null),
            (MonsterParticles + "atlasexiles/adjudicatormonsters", null),
            (Beings + "atlasexiles/adjudicatorinfluencemonsters", null),
            (Beings + "atlasexiles/basiliskinfluencemonsters", null),
            (Beings + "atlasexiles/crusaderinfluencemonsters", "Crusader influence"),
            (Beings + "atlasexiles/eyrieinfluencemonsters", null),
            (Cast + "league_abyss/farudincorpsestrider", null),
            (Cast + "league_abyss/soulslash/wave", null),
            (Cast + "league_faridun/goldenvolatile", "Golden volatile"),
            (Beings + "leagueazmeri/bansheeremake", "Banshee"),
            (Beings + "leagueazmeri/giantuglytoadcritter", "Giant toad"),
            (Beings + "leagueexpedition/urchin", "Urchin"),
            (Cast + "leagueharvest/monster_plants/bulb/tier_03", null),
            (Cast + "leagueharvest/monster_plants/scale/tier_03", null),
            (Cast + "leagueharvest/monster_plants/thorn/tier_03", null),
            (Cast + "league_heist/robot", "Heist robots"),
            (Cast + "league_ultimatum/general_combat/fx/vaal_ape/blood_impact.pet", null),
        ]),
        (FolderGroup.Ground,
        [
            (Spells + "target_ground", null),
            (Spells + "unblockable_marker", null),
            (Spells + "ground_effects/caustic", "Caustic ground"),
            (Spells + "ground_effects/chimera_smoke", "Chimera smoke"),
            (Spells + "ground_effects/evil", null),
            (Spells + "ground_effects/evil_red", null),
            (Spells + "ground_effects_v2/caustic_arrow_ground", "Caustic Arrow ground"),
            (Spells + "ground_effects_v2/desecrated", "Desecrated ground"),
            (Spells + "ground_effects_v2/desecrated_maligaro", "Desecrated ground, Maligaro"),
            (Spells + "ground_effects_v2/desecrated_red", "Desecrated ground, red"),
            (Spells + "ground_effects_v2/smoke_blind_chimera", "Chimera smoke"),
            (Spells + "ground_effects_v3/caustic", "Caustic ground"),
            ("metadata/particles/ground_effects_v2/ice_mercury", null),
            ("metadata/particles/ground_effects_v2/smoke_blind_chimera", "Chimera smoke"),
            (Places + "labyrinth/traps", "Labyrinth traps"),
            (PlaceParticles + "labyrinth", "Labyrinth"),
            (Cast + "league_ultimatum/mechanics/arena_limit.ao", "Ultimatum: edge of the arena"),
            (Cast + "league_ultimatum/mechanics/poison_cloud.ao", "Ultimatum: poison cloud"),
            (Cast + "league_ultimatum/mechanics/poison_cloud_large.ao", "Ultimatum: poison cloud"),
            (Cast + "league_ultimatum/mechanics/fx/arena_limit.pet", "Ultimatum: edge of the arena"),
            (Cast + "league_ultimatum/mechanics/fx/poison_cloud.pet", "Ultimatum: poison cloud"),
            (Cast + "league_ultimatum/mechanics/fx/poison_cloud_loop.pet", "Ultimatum: poison cloud"),
            (Cast + "league_ultimatum/mechanics/fx/poison_cloud_loop_cyl.pet", "Ultimatum: poison cloud"),
        ]),
        (FolderGroup.Portals,
        [
            (Spells + "portal", "Portals"),
            (Spells + "player_portal", "Portals of players"),
            (Places + "act5/entrance_portal", "Act 5: entrance portal"),
            (Places + "aow/elder/elder_portal", "Elder portal"),
            (Places + "lab_portals", "Labyrinth portals"),
            (Places + "redportal", "Red portal"),
            ("metadata/effects/misc/synthesis_zana_portal", "Zana's portal, Synthesis"),
            ("metadata/effects/misc/upgraded_side_area", null),
            (Cast + "league_blight/blight_portal_type", "Blight portals"),
            (MonsterParticles + "league_blight/blight_portal_type", "Blight portals"),
            (Cast + "breach/mainhive_breach_portal", "Breach portal, main hive"),
            (Cast + "breach/stabilised_breach_portal", "Breach portal, stabilised"),
            (Places + "waypoint", "Waypoints"),
            (Places + "hideout/waypoint", "Hideout waypoint"),
            (Places + "hideout/waypoint_hidewarprune", "Hideout waypoint"),
            (Places + "league_deepwater/waypoint", "Deepwater waypoint"),
            (PlaceParticles + "waypoint", "Waypoints"),
            (PlaceParticles + "league_delve/waypoint", "Delve waypoint"),
            (PlaceParticles + "league_delve/waypoint_02", "Delve waypoint"),
            ("metadata/mapdevices", "Map devices"),
            (Shop + "hideout/mapdevice", "Map device, hideout"),
            (Shop + "misc/mapdevice", "Map device"),
            (Shop + "town_portals", "Town portals"),
            (Shop + "waypoint", "Waypoints"),
        ]),
        (FolderGroup.Leagues,
        [
            (Cast + "endgame_four", null),
            (Places + "endgame/rituals", "Rituals"),
            (Cast + "league_ritual/lightning_ritual", "Lightning ritual"),
            (Cast + "league_ritual/chaos_ritual", "Chaos ritual"),
            (Cast + "league_ritual/fire_ritual", "Fire ritual"),
            (Cast + "league_ritual/cold_ritual", "Cold ritual"),
            (Cast + "league_ritual/ritual_rune", "Ritual rune"),
            (Beings + "leagueritual", "Ritual"),
            (Places + "abyss_chasm", "Abyss chasms"),
            (PlaceParticles + "abyss_chasm", "Abyss chasms"),
            (Places + "league_abysstwo", "Abyss"),
            (Cast + "league_abyss/explodingrunes", "Abyss: exploding runes"),
            (Cast + "league_affliction/encounter_object", null),
            (Cast + "league_affliction/endgame", null),
            (MonsterParticles + "league_affliction/encounter_object", null),
            (Cast + "league_azmeri/clickable_object", null),
            (Cast + "league_azmeri/guiding_light", "Azmeri: guiding light"),
            (Cast + "league_azmeri/resources/guiding_light", "Azmeri: guiding light"),
            (Cast + "league_azmeri/resources/wisp_doodads", "Azmeri: wisps"),
            (Beings + "leagueazmeri/guidinglight", "Azmeri: guiding light"),
            ("metadata/chests/blightchests", "Blight chests"),
            (PlaceParticles + "chests/league_blight", "Blight chests"),
            (Cast + "league_blight/blight_paths", "Blight paths"),
            (Cast + "league_blight/fungal_core", "Blight: fungal core"),
            (Cast + "league_blight/npc", "Blight: characters"),
            (Cast + "league_blight/pump", "Blight pump"),
            (Cast + "league_blight/rewardsystem", "Blight rewards"),
            (Places + "breach", "Breach"),
            (Cast + "breach/commander_spawn", null),
            (Places + "league_deepwater", "Deepwater"),
            (Places + "league_deepwater/batysphere", "Deepwater: bathysphere"),
            (Places + "league_deepwater/craftingapparatus", "Deepwater: crafting apparatus"),
            (Places + "league_deepwater/extractiondevice", "Deepwater: extraction device"),
            (Places + "league_deepwater/fairgravesbarrier", "Deepwater: Fairgraves' barrier"),
            (Places + "league_deepwater/filming", null),
            (Places + "league_deepwater/ghostflamelanterns", "Deepwater: ghostflame lanterns"),
            (Places + "league_deepwater/indicater", null),
            (Places + "league_deepwater/shiptank", null),
            (Places + "league_deepwater/stonecircles", "Deepwater: stone circles"),
            (Places + "league_deepwater/water", "Deepwater: water"),
            (Cast + "league_deepwater/general_effects", null),
            (Cast + "league_deepwater/graftsystem", null),
            (Cast + "league_deepwater/mechanics", null),
            (Cast + "league_deepwater/notables", null),
            (Cast + "league_delirium/deliriumobject", null),
            (Places + "hideout/delirium", "Delirium in the hideout"),
            (MonsterParticles + "league_delve/general", "Delve"),
            (Places + "league_expedition_new/volatileverisium", "Expedition: volatile verisium"),
            (Cast + "league_expedition", "Expedition"),
            (Cast + "league_expedition_new", "Expedition"),
            ("metadata/miscellaneousobjects/expedition", "Expedition"),
            (Beings + "leagueexpedition/npc", "Expedition: characters"),
            (Places + "league_faridun", "Faridun"),
            ("metadata/miscellaneousobjects/faridun", "Faridun"),
            ("metadata/miscellaneousobjects/harvest", "Harvest"),
            (Cast + "league_hellscape/mechanics", null),
            (Places + "league_incursion/alva_cazar_altar", "Incursion: Alva's altar"),
            (PlaceParticles + "league_incursion", "Incursion"),
            (Places + "league_kalguuransettlers", "Kalguuran Settlers"),
            (Cast + "leaguekalguur", "Kalguur"),
            ("metadata/terrain/doodads/leagues/settlers", "Settlers"),
            (Cast + "league_legion/endgame", null),
            (Cast + "league_legion/monolith", "Legion monolith"),
            (Cast + "league_legion/rewardsystem", "Legion rewards"),
            (MonsterParticles + "league_legion/endgame", null),
            (MonsterParticles + "league_legion/eternalempire", "Legion: Eternal Empire"),
            (MonsterParticles + "league_legion/karui", "Legion: Karui"),
            (MonsterParticles + "league_legion/maraketh", "Legion: Maraketh"),
            (MonsterParticles + "league_legion/rewardsystem", "Legion rewards"),
            (MonsterParticles + "league_legion/templar", "Legion: Templar"),
            (MonsterParticles + "league_legion/vaal", "Legion: Vaal"),
            (Cast + "prophecy_league", "Prophecy"),
            (Places + "league_sanctum", "Sanctum"),
            (Cast + "league_sanctum", "Sanctum"),
            (Beings + "marakethsanctumtrial", "Maraketh Sanctum trial"),
            (Cast + "league_ultimatum/mechanics", "Ultimatum"),
            (Beings + "leagueultimatum", "Ultimatum"),
            (Places + "eclipse_league", "Eclipse"),
            (Places + "tempest_league", "Tempest"),
        ]),
        (FolderGroup.Skills,
        [
            ("metadata/particles/curses_02/orbs", "Curse orbs"),
        ]),
        (FolderGroup.Surroundings,
        [
            (Places + "wells", "Wells"),
            (Places + "endgame/shrines", "Shrines"),
            (Places + "shrine", "Shrines"),
            (PlaceParticles + "dark_shrines", "Dark shrines"),
            (Places + "endgame/strongboxes", "Strongboxes"),
            (Cast + "strongbox_explode", "Explosion of strongboxes"),
            (MonsterParticles + "strongbox_explode", "Explosion of strongboxes"),
            (Places + "clickable_objects", "Things to click on"),
            (Places + "artifacts", null),
            (Places + "act8", "Act 8"),
            (Places + "maps", "Maps"),
            (PlaceParticles + "act3/blood_temple", null),
            ("metadata/effects/weather_attachments/act4", "Act 4 weather"),
            ("metadata/terrain", "Terrain"),
        ]),
        (FolderGroup.Other,
        [
            ("metadata/effects/quest", "Quests"),
            ("metadata/questobjects/act5", "Act 5 quest objects"),
            ("metadata/questobjects/act8", "Act 8 quest objects"),
            ("metadata/items", "Items"),
            ("metadata/npc", "Characters"),
        ]));

    /// <summary>The folders that have a group or a name.</summary>
    public static IEnumerable<string> Folders => Table.Keys;

    public static FolderName For(string folder) => Table.GetValueOrDefault(folder, Unknown);

    public static Phrase TitleOf(FolderGroup group) => group == FolderGroup.Portals ? T("Portals and waypoints") : Phrase.Known(group.ToString());

    /// <summary>Every name in the table. Each has a translation, or is a name from the game.</summary>
    public static IEnumerable<string> Names => Table.Values.Select(f => f.Name).OfType<string>().Distinct();

    // Add throws for a folder that is in two groups.
    private static Dictionary<string, FolderName> Build(params (FolderGroup Group, (string Folder, string? Name)[] Folders)[] groups)
    {
        var table = new Dictionary<string, FolderName>(StringComparer.Ordinal);
        foreach (var (group, folders) in groups)
        {
            foreach (var (folder, name) in folders)
                table.Add(folder, new FolderName(group, name));
        }
        return table;
    }
}
