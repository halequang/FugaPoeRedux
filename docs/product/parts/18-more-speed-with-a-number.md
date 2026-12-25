# Part 18: more speed, with a number

Two features about the frame rate, from the upstream issues, the patched files and the game log of one PoE 2 install, read on 2026-12-23. PoE 1 was not measured.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| A player with a weak PC chooses patches | The app and the README cannot say which patch makes the game faster, or by how much. Nobody has measured it | Read; #7, #27, #36 and #60 are about speed | `speed-check` |
| A player wants the effects of monsters gone and their own skills visible | They would have to keep every folder of the players' skills by hand | Read; #5, #36, #60, and #44 for one monster | `monster-effects` |

| | Feature | Can hide a danger | Size |
|---|---|---|---|
| **Built** | `speed-check` | No | S |
| **Later** | `monster-effects` | Yes, by its purpose | S |

**Looked at, and not proposed.**
- *Faster loading (#7).* In the game log, 4,339 area changes took a median of 0.5 seconds from "Generating level" to the scene, and nine of ten took under 1.5. That is one PC, with patches in an unknown state, and may not be all of the wait. It gives no reason for a feature.
- *Sharing settings (#23, #43).* `profiles` has it.

### `speed-check`: measure what each patch gives

**As** a player with a weak PC, **I want** to know which patches help, **so that** I do not hide things for nothing.

**Rules**
- **MS-1** `docs/harness/speed-check.md` says how to measure: one PC, the same game version and settings, no frame limit, and a frame time tool that runs outside the game.
- **MS-2** Two scenes: standing still in a hideout or town, and a fight that can be repeated. Each is run three times for 60 seconds.
- **MS-3** The rounds are: no patch, each of Effects, Particles, Shadows, Light, Environment and Screen Filters alone, and all of them together. "No patch" is measured again at the end. If it differs from the first by more than a patch gains, the numbers do not count.
- **MS-4** The result is the average and the slowest 1% of frames, with the PC, the game, its version and the date.
- **MS-5** The README names a gain only for a patch that was measured, and says on which PC. "No difference" is written down too.
- **MS-6** The app shows no numbers: they differ too much between PCs.

**Accepted when**
- *Given* the page, *when* the owner follows it for one game, *then* each patch of MS-3 has a gain, "no difference" or "not measured".
- *Given* a patch without a measurement, *then* neither the README nor its description promises speed.

**Built** on 2026-12-25: [speed-check.md](../../harness/speed-check.md). Nobody has measured with it yet. Choices made while building it:

- The page names CapFrameX, with its overlay off, so that nothing is put into the game.
- A gain counts only when it is bigger than the noise: the difference between the two rounds without patches, or between the runs in one of them. If these two rounds differ by more than 10%, no number of that scene counts.
- Clean and Safe are an extra round, for EP-8 of `effect-presets`.
- `scripts/check.cs` fails when the README promises speed while the page has no result.

**Relation.** `play-check` looks whether a patch works, this one whether it pays. EP-8 of `effect-presets` waits for its number, and so does the claim in #60 that silence is faster.

### `monster-effects`: hide only what monsters cast

**As** a player in crowded maps, **I want** the effects of monsters gone and mine visible, **so that** the game runs better and I still see what I do.

**Counted.** Of the 20,248 files patched in this install, 11,361 are effect files in folders of monsters, and 4,911 are in the other folders of `metadata/effects/spells`, most of them named after skills.

**Rules**
- **ME-1** `effect-presets` gets one more choice, "Monsters only", for Effects and Particles.
- **ME-2** It changes only files under these folders, where the game has them: `metadata/effects/spells/monsters_effects`, `metadata/particles/monster_effects` and `metadata/monsters`.
- **ME-3** The built-in kept folders stay kept in it, and so does everything that "Show dangerous ground" and "Show things to find" keep.
- **ME-4** The panel says: "Hides attacks of monsters. You may not see what kills you." It is never chosen for the player.
- **ME-5** The effects of the player and of the party cannot be told apart, and the panel does not suggest it.

**Accepted when**
- *Given* "Monsters only", *when* applied, *then* no file outside the folders of ME-2 changes, and files changed before hold their originals.
- *Given* a kept folder inside them, *then* its files hold their originals.

**Relation.** The opposite, hiding skills and showing monsters, is close to the Safe choice of `effect-presets`. Technically this is a list of `hide-only`, so build it after both.

**Recommendation.** Wait for `speed-check`. If hiding effects of monsters gains little, this takes away warnings for nothing, and it should be dropped.
