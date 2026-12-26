# Part 13: a kept effect that is still hidden

Two features about one gap: Effects and Particles are two patches with two lists, but in the game they draw one effect. Written on 2026-12-23. "Run" means the app's own code was run on a generated install.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| The player keeps the folder of a boss in Effects, and Particles is on too | The boss keeps its effect packs and objects (`.epk`, `.ao`). Its particles and trails (`.pet`, `.trl`) in the same folder are emptied. The result is a plain success | Run | `keep-together` |
| The same with the built-in lists | 90 of the 132 folders kept in Effects for PoE 1 are not kept in Particles, and 96 of 169 for PoE 2. Among them are poison and desecrated ground, Labyrinth traps and the Abyss liches | Counted from the lists. How many of these folders hold particles is not known: that needs the real game | `keep-together` |
| A kept effect uses a particle file from another folder, such as `metadata/particles` | Particles goes by the folder of the file, so it is emptied | Read. How often the game does this is not known | `keep-parts` |
| The player keeps folders and turns on Black Screen | Black Screen empties them too | Run | None: it is experimental and hides everything on purpose |

Microtransactions does not have this gap: one patch and one list cover all four file types.

| | Feature | Size |
|---|---|---|
| **Built** | `keep-together` | S |
| **Built** | `count-kept-parts` | S |
| **Later** | `keep-parts` | M |

### `keep-together`: keep a folder once

**As** a player who wants to see a boss attack, **I want** to keep its folder once, **so that** no other patch hides half of it.

**Rules**
- **KT-1** Next to Add in Effects and Particles is a box that is on at the start: "Also in Particles", or "Also in Effects". With it, the folder goes into both lists, also when the other patch is off.
- **KT-2** A folder under `metadata/particles` is offered for Particles only: Effects has no files there.
- **KT-3** "Stop keeping" removes the folder from this list. If the other list has the same folder, the row then offers "Also stop in Particles" until the panel closes.
- **KT-4** A folder that the player added to one list only, while the other patch is on and does not cover it, says so in its row: "Particles still hides its particles", with a button that adds it there.
- **KT-5** A folder counts as covered as the patches match it, by the start of its path.
- **KT-6** KT-4 is not shown for built-in folders. They are checked once by a developer, see below.
- **KT-7** The two lists stay two lists in the settings. Lists of older versions load unchanged, and no folder is added without a click.

**Accepted when**
- *Given* Effects and Particles on, *when* a folder is added in Effects with the box on, *then* after Apply all its `.epk`, `.ao`, `.pet` and `.trl` files hold their originals.
- *Given* settings from 1.2.4 with a folder in Effects only, *when* the panel opens, *then* its row says that Particles still hides its particles, and nothing else changed.
- *Given* the box off, *when* a folder is added, *then* only that list has it.

**Check first.** On a copy of each real game, count the `.pet` and `.trl` files in each built-in folder that only Effects keeps. A folder with none needs nothing. For the others the owner decides in the game whether the warning is still clear without its particles. Some may be left out on purpose: `poison_cloud.ao` is kept in Effects, and its particles by their own names in Particles.

**Counted for PoE 2** on 2026-12-23, on one real install; PoE 1 is still open. Of the 96 folders that only Effects keeps, 5 hold particles that Particles empties, 704 files in all:

| Folder | Files |
|---|---|
| `metadata/terrain` | 605 |
| `metadata/effects/quest` | 49 |
| `metadata/effects/environment/maps` | 34 |
| `metadata/effects/spells/monsters_effects/league_abyss/farudincorpsestrider` | 15 |
| `metadata/effects/spells/monsters_effects/league_blight/blight_paths` | 1 |

So the built-in lists for PoE 2 have a much smaller gap than 96 folders suggest. The owner should look at `farudincorpsestrider` first, because it is a monster. The rules above are still needed for folders that players add.

**Built** on 2026-12-23, and not yet tried in a game. Choices made while building it:
- In Effects, Add is off for a folder that only Particles has files in, and a line says to add it there. This also holds for single files, such as a `.pet`.
- A folder of shop effects gets no note: neither patch changes it, as Microtransactions has its own list.

**Relation.** `effect-presets` changes the same lists, so make this check before writing its Safe list. `folder-search` shows numbers per patch and should show both. In "Hide only these" of `hide-only`, the box means that both patches hide the folder.

### `count-kept-parts`: count what kept effects lose

**As** the owner, **I want** one command that counts the particles that kept effects lose, **so that** I can decide about `keep-parts` and which folders to add to the list of Particles.

**The problem.** The count for PoE 2 below was made once by hand. It cannot be repeated, and PoE 1 was never counted.

**Rules**
- **CK-1** `game-check` reads every pack and object that Effects keeps, and counts the `.pet` and `.trl` files that they name and Particles would empty, with the built-in lists of both.
- **CK-2** It also counts them with the packs and objects that a kept one names, and so on. Each file is read once, so that a circle ends.
- **CK-3** It names the folders of those files for each kept entry of Effects.
- **CK-4** The report shows the ten entries that lose most. `--save` writes the whole list beside the numbers, and a later run says if the numbers changed. They never make the check fail.
- **CK-5** On a patched game it reads the originals from the backup. What it cannot know is counted as not read.
- **CK-6** Names of files that the game does not have are counted too: many of them would mean that the names are read wrongly.

**Check on a real game.** The direct numbers for PoE 2 should be near those of 2026-12-23 below. How the files write a name was not looked up again: the tests use made-up packs and objects.

### `keep-parts`: keep what a kept effect uses

**As** a player, **I want** a kept effect to look whole, **so that** I do not have to know in which folder the game keeps its particles.

**Rules**
- **KP-1** When Effects keeps an effect pack or object, Particles leaves alone the `.pet` and `.trl` files that it names, wherever they are.
- **KP-2** This holds only while both patches are on. With Particles alone, its own list decides.
- **KP-3** If a kept effect names another pack or object, that one is kept too, with its particles. Each file is followed once, so that a circle ends.
- **KP-4** A file that a kept and a hidden effect share stays visible.
- **KP-5** Shop effects stay with their own patch.
- **KP-6** The log says how many files were kept this way, and names the first ten.
- **KP-7** If a file cannot be read this way, the lists decide as today, and Apply goes on.
- **KP-8** The files are read from their originals, so that applying twice gives the same result.

**Accepted when**
- *Given* a kept pack that names a file under `metadata/particles`, *when* applied, *then* that file holds its original and its neighbours are emptied.
- *Given* no folder kept, *then* the result is the same as today, byte for byte.

**Check first.** Count on both real games how many kept packs and objects name particles outside their own folder, and how many files that would keep. If it is a few, add their folders to the built-in lists instead. If it is thousands, the patch hides too little and this should not be built.

**Counted for PoE 2** on 2026-12-23, on one real install with the built-in lists; PoE 1 is still open:
- 2,051 kept packs and objects name a particle file that Particles would empty. Together they name 2,774 such files, 9% of the 31,951 it sweeps.
- They also name 758 packs and objects that Effects does not keep. Those were not followed further, so the real number is higher.
- The largest groups are Heist bosses and robots, the Elder guardians, map bosses and Expedition remnants. Many others are scenery and items.

**Recommendation.** Do not build it for every kept folder. First add the particle folders of bosses to the built-in list of Particles, as part of the check in `keep-together`, and count again with `scripts/game-check.cs` (`count-kept-parts`).

**Risk.** It reads more files in each Apply. Measure it with `scripts/benchmark.cs`.
