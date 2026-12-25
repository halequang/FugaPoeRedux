# Part 17: what players look for, and proof that it works

Two features, from the files of one real PoE 2 install and from `feature_list.json`, both read on 2026-12-23. PoE 1 was not measured, and nothing here was looked at in the game yet.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| A rare item drops, or a shrine is near | With the built-in lists, Effects and Particles empty the files named for rare drops, shrines, quest markers and checkpoints | Measured; #22 and #75 report a portal and a map effect that went missing | `things-to-find` |
| Someone asks whether a patch works | None of the 18 patches has a recorded look in the game. Each has its own check, so a tester has to put a session together alone | Read | `play-check` |

| | Feature | Can lose something for the player | Size |
|---|---|---|---|
| **Built** | `play-check` | No | S |
| **Next** | `things-to-find` | Yes, a reward | S |

**Recommendation.** Before this part, 62 features were planned and 36 built ones were `unverified`. Do `play-check` before more specs are written: several of them wait for the same look in the game.

### `things-to-find`: see what you are looking for

**As** a player with effects off, **I want** to see drops, shrines and markers, **so that** I do not walk past them.

**Counted.** Files that the built-in lists do not keep:

| What | Folder | Effects | Particles |
|---|---|---|---|
| Rare drops | `metadata/effects/misc/rareitem_drop` | 10 | 12 |
| Shrines | `metadata/shrines` | 61 | 54 |
| Quest markers | `metadata/effects/misc/quest_indicator` | 9 | 13 |
| Checkpoints | `metadata/terrain/doodads/checkpoints` | 0 | 30 |
| Strongboxes | `metadata/effects/environment/chests/strongboxes` | 27 | 12 |

**Rules**
- **TH-1** Effects and Particles have one option together, "Show things to find". Changing it in one changes it in the other.
- **TH-2** With it on, both patches keep the folders above, where the game has them.
- **TH-3** A folder joins the table only after someone saw in the game what it shows. A comment says who, when and in which game.
- **TH-4** It is built like the option of `ground-dangers`, and stands next to it: its folders are not in the list of kept folders, and a line above the list says that they are kept.
- **TH-5** It is on for new players and off for those who already use the patch. Missing a drop is not a danger, so EP-9 holds here.
- **TH-6** The choices of `effect-presets` do not change it.

**Accepted when**
- *Given* Effects and Particles on and the option on, *when* applied, *then* every file in these folders holds its original.
- *Given* the option off, *then* the result is the same as today, byte for byte.
- *Given* settings from 1.2.4, *when* they load, *then* the option is off.

**Check first.** With Effects and Particles on, walk to a shrine, a checkpoint and a strongbox, and drop a rare item. What can be seen anyway leaves the table. The names of the folders do not prove what they draw.

**Limit.** The colors and beams of an item filter are not covered: nobody checked which files draw them. #22 does not say which game it is about, and no folder was found for its portal or for the map effect of #75.

### `play-check`: one session that proves the patches

**As** the owner, **I want** one list to walk through while playing, **so that** a patch is known to work and not only thought to.

**Rules**
- **PC-1** `docs/harness/play-check.md` has the `verify` texts of the 18 patches, in the order of a session: before the game starts, login and loading, town, one map, Atlas.
- **PC-2** Each line says what to do, what must be seen, and what it looks like when it fails.
- **PC-3** Patches that hide each other's result are in separate rounds. Black Screen has its own round, at the end.
- **PC-4** The looks that planned features wait for are marked in the same list: `ground-dangers`, `things-to-find`, `delirium-own-switch`, `louder-icons` and `corpse-boss-revive`.
- **PC-5** The session starts with a copy of the game or a backup that was checked, and ends with Restore original.
- **PC-6** The result goes into `evidence`: date, game, its version, Steam or standalone, and what was seen. Only then is a patch `passing`. A look in one game does not count for the other.
- **PC-7** `scripts/check.cs` fails when a patch of the catalog is not in the list.

**Accepted when**
- *Given* the list, *when* the owner walks through it for one game, *then* each of its patches ends as seen, failed or not looked at.
- *Given* a new patch without a line in the list, *when* `./init.sh` runs, *then* it fails and names the patch.

**Built** on 2026-12-23: [play-check.md](../../harness/play-check.md). Nobody has walked through it yet. Choices made while building it:
- There are seven rounds. Environment and Screen Filters are apart, because Environment also turns off the filters of an area. Light is alone: without light, neither shadows nor dark edges can be judged.
- Round 1 hides no effects, so it is also the picture that rounds 4 and 5 are compared with.
- PC-5: the backup cannot be checked before `backup-check` is built. The session starts with a copy of the backup folder and with Restore original instead, which compares every original with its hash since `checked-originals`.
- PC-7 also fails for a patch that is in the list twice and for an id that does not exist.

**Relation.** `game-check` finds out whether a patch still finds its files, without the game. Only `play-check` shows whether the player sees the result.
