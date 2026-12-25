# Part 16: what players see in the game

Three features from the upstream issues, compared with one real PoE 2 install on 2026-12-23. "Measured" means counted in its files, without writing to it. PoE 1 was not measured, and nothing here was looked at in the game yet.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| The player walks with Effects on and the built-in list | The effect files for burning, shocking, scorched, lightning and ice ground are emptied. The owner still sees such ground in PoE 2, so other files seem to draw it. Of 27 folders with ground effects, only 4 are kept. The Safe list planned in `effect-presets` does not have the others either | Measured; #40 and #71 ask to see the ground | `ground-dangers` |
| The launcher puts its own files back after each Apply | The app says "probably by a game update. Apply again." That never helps. It happened to players of the standalone client in December, and was fixed upstream on 2026-12-13 | Read; #63, #64, #65, #66 | `launcher-loop` |
| The player looks for a strongbox or an encounter on the map | The game marks many of them, but the player cannot choose a clearer icon, as Monster Icons allows for monsters | Measured; #62 and #77 ask for a highlight | `louder-icons` |

| | Feature | Can hide a danger | Size |
|---|---|---|---|
| **Later** | `ground-dangers` | Yes, if Particles hides the ground | S |
| **Next** | `launcher-loop` | No | S |
| **Later** | `louder-icons` | No | M |

**Looked at, and not proposed.**
- *Brighter areas.* 608 of the 1,068 area files have an `exposure` value, so it looks possible. Nobody has asked for it.
- *Hiding parts of the screen.* The in-game `.ui` files are nearly all help pages and menus. The life and skill bars are in one file, and hiding that is no help.

### `ground-dangers`: see the ground that hurts

**As** a player with effects off, **I want** to see dangerous ground, **so that** I do not die to something the app hid.

**Rules**
- **GD-1** Effects and Particles have one option together, "Show dangerous ground". Changing it in one changes it in the other.
- **GD-2** With it on, both patches keep these folders, under `metadata/effects/spells` and `metadata/particles`, where the game has them:

| Group | Folders |
|---|---|
| `ground_effects` | `fire`, `lightning`, `ice`, `caustic`, `evil`, `tar`, `vaal_cloud`, `vaal_cold_snap`, `devouring_darkness`, `despair_geyser`, `malachai_sporeground`, `quicksand` |
| `ground_effects_v2` | `desecrated`, `tar` |
| `ground_effects_v3` | `burning`, `scorched`, `shocking`, `brittle`, `sapping`, `profane`, `caustic` |

- **GD-3** Ground that helps the player or only blocks the view stays hidden: `holy`, `consecrated`, `haste` and the smoke folders.
- **GD-4** The option is on for new players. For the others see question 11.
- **GD-5** The folders of the option are not in the list of kept folders, so that nobody removes one by accident. A line above the list says that they are kept.
- **GD-6** The Safe choice of `effect-presets` turns the option on. Clean leaves it as it is.

**Accepted when**
- *Given* Effects and Particles on and the option on, *when* applied, *then* every file in the folders of GD-2 holds its original.
- *Given* the option off, *then* the result is the same as today, byte for byte.
- *Given* a game patched by an older version, *when* the option is on and the player applies again, *then* these files get their originals back.

**Seen on 2026-12-23.** The owner sees burning or shocked ground in PoE 2. In the game as it was before that morning's Apply, Effects had changed these files and Particles had not. The Apply came between that count and the look, and nobody confirmed that Effects was still on. So this went from **Now** to **Later**: with Effects alone, the ground can probably be seen.

**Still open.** The same look with Particles on too, which empties other files of the same ground. That is round 5 of [play-check.md](../../harness/play-check.md). If the ground can be seen there as well, drop this feature and question 11.

**Check first.** The owner stands on burning and shocked ground in PoE 2 with only Effects on, and then with the option. If the ground can be seen without the option, the game draws it from other files and this is not needed. The same ground may come from the player's own skills, so also look whether it becomes too much.

**Relation.** The names tell what the folders are for, not whether a monster or a player makes the ground. `hide-only` can take single ones out.

### `launcher-loop`: say when applying again will not help

**As** a player whose launcher undoes the patches, **I want** to know that, **so that** I do not apply again and again.

**Rules**
- **LL-1** Apply remembers a fingerprint of the game's own list of bundles: their names and sizes, without PoeRedux's.
- **LL-2** If patched files were replaced and the fingerprint is different, the game was updated. The notice stays as it is, without "probably".
- **LL-3** If it is the same, nothing was updated. The notice says: "Your launcher put its own files back, or they were verified."
- **LL-4** If that happens again after the next Apply, the notice says: "Your launcher undoes the patches each time. Applying again will not help until there is a new PoeRedux." It has a button to the releases page.
- **LL-5** The app does not read the game's log for this: it holds the chat of the player.
- **LL-6** The fingerprint and the count go into the log and into a `problem-report`.

**Accepted when**
- *Given* a patched install whose index was put back to the one before, *when* the app opens, *then* LL-3 shows, and after another round LL-4.
- *Given* an index with a new or changed bundle, *then* the notice says that the game was updated, and the count starts again.

**Built** on 2026-12-23. The fingerprint and the count are in the backup list of the install, so "Leave it" and Restore start the count again. After an Apply by an older version nothing is known, and the notice keeps its "probably". An update that changes no size of a bundle passes for the launcher's work. The report of LL-6 gets both from the log.

**Relation.** `undone-on-purpose` adds the buttons to the same notice. A player who verifies twice on purpose sees LL-4 too, so "Leave it" must be there first.

### `louder-icons`: a clearer icon for what the game already marks

**As** a player who misses things on a busy map, **I want** to choose the icon of strongboxes and encounters, **so that** I see them at once.

**Rules**
- **LI-1** Monster Icons gets a section "Already on the map", with one line for each kind that this game marks.
- **LI-2** Each line starts as "Game's icon", which changes nothing, and can be set to any icon of the picker.
- **LI-3** Only the name of the icon in the object changes. When it shows and when it goes away stays as the game made it.
- **LI-4** Objects whose icon a script sets are not offered.
- **LI-5** An icon that means a state, such as an active mirror, keeps its other states.

**Accepted when**
- *Given* an object with an icon and one that inherits it, *when* another icon is chosen, *then* both show it, and their other lines are unchanged.
- *Given* "Game's icon", *then* no file changes.

**Check first.** Change the icon of strongboxes on a copy of the game and look at the map before, during and after opening one.

**Relation.** It takes over a part of `league-icons` for PoE 2, see the counts there in the [roadmap](../roadmap.md#league-icons-encounters-on-the-minimap).
