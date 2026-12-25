# Roadmap

Six more features, found by checking how the app works today, are in [requirements.md](requirements.md). Its first one, `backup-per-install`, prevents losing originals and goes before everything here.

What to build next, and why. Each feature is also in [feature_list.json](../../feature_list.json) under the same id.

**Written:** 2026-12-22, for version 1.2.4. **Status:** the owner approved starting with `reapply-notice`. The other priorities are proposals.

## Who it is for

Players who want a clearer screen or more frames per second and who do not know how the game stores its files. They apply once per league or game update and want to forget the tool until the next one.

## What the evidence says

The source is the public issue list of the upstream project, `Gineticus/PoeRedux`, read on 2026-12-22. Numbers like #71 are issues there. It shows what people who write issues want, not how all players use the app: there is no usage data, and most issues have few or no votes.

1. **Updates and broken installs cost the most trust.** Patches stop working after an update, or an error does not say what to do: #41, #61, #65, #67, #69, #70.
2. **People cannot find the game file**, above all on Steam: #10, #14, #32, #42.
3. **Hiding effects hides danger.** Players want fewer effects but die to the ones they cannot see: #22, #40, #60, #71, #75.
4. **People want to see more on the map**: #62, #76, #77.

## Priorities

| | Feature | Problem | Size |
|---|---|---|---|
| **Built** | `effect-presets` | Dangerous effects are hidden | S |
| **Built** | `reapply-notice` | An update undoes patches without a word | M |
| **Built** | `find-game` | The game file is hard to find | M |
| **Now** | `corpse-boss-revive` | A boss can be invisible | S |
| **Next** | `apply-preflight` | Errors do not say what to do | M |
| **Next** | `league-icons` | League encounters are easy to miss | M |
| **Built** | `problem-report` | Reports lack what is needed to fix them | S |
| **Built** | `folder-search` | Kept folders need paths nobody knows | M |
| **Next** | `find-bad-patch` | Finding the patch that breaks the game is manual | M |
| **Built** | `profiles` | Settings cannot be shared or switched | M |
| **Later** | `mute-sounds` | Some sounds annoy | M |
| **Built** | `quick-apply` | Applying again after each update takes several steps | S |
| **Later** | `atlas-highlight` | Wanted maps are easy to scroll past | L |

Sizes compare the features with each other. They are guesses until someone looks at the game files.

"Now" puts safety and trust before new patches: a new patch is worth little to someone whose patches silently stopped working.

## Now

### `effect-presets`: choose how much to hide

**Story.** As a player I want to hide clutter but still see what can kill me, without learning folder paths.

Rules and tests: [requirements.md](requirements.md#part-6-the-roadmaps-next-features-in-detail).

### `reapply-notice`: say when an update removed the patches

**Story.** As a player I want to know that an update undid my patches before I am in a map.

When the app opens, it compares the backup list with the game index. If files it patched no longer come from its bundles, the status bar turns yellow: "1,204 patched files were replaced, probably by a game update. Apply again." It says "probably" because Verify integrity and an interrupted Apply look the same.

**Accepted when**
- It appears after an update and after Verify integrity, and goes away after Apply or Restore.
- It never appears when nothing changed, or right after an Apply.
- It opens the game file read-only, works while the game runs, and does not delay the window.
- A missing or unreadable game file shows no notice and no error.

**Built.** `GameIndex.CountReplaced` tells this from the index alone, so no game file is unpacked. It still has to be tried on a real install.

**Not included.** Applying automatically, or running in the background.

### `find-game`: fill in the game file

**Story.** As a Steam user I want the app to find my game, because I have no `Content.ggpk` and do not know what `_.index.bin` is.

Rules and tests: [requirements.md](requirements.md#part-6-the-roadmaps-next-features-in-detail).

### `corpse-boss-revive`: keep revived bosses visible

**Story.** As a player I must see the boss I am fighting.

Rules and tests: [requirements.md](requirements.md#part-6-the-roadmaps-next-features-in-detail).

## Next

### `apply-preflight`: check before writing

**Story.** As a player I want to be told what is wrong and what to do, before anything changes.

Rules and tests: [requirements.md](requirements.md#part-6-the-roadmaps-next-features-in-detail).

### `league-icons`: encounters on the minimap

**Story.** As a player I want to see Ritual altars, Breaches, Delirium mirrors and Expedition detonators on the map (#62).

**Accepted when**
- Monster Icons has a switch and an icon for each encounter, in a section of its own, off by default.
- An icon goes away when the encounter is finished.
- Encounters the game already marks do not get a second icon.
- Only encounters that exist in the selected game are listed.

**Start from.** `MonsterIcons.Objects.cs` already does this for Breach and Delve chests.

**Check first.** Whether this also covers the Vaal Temple encounters of #77. If the object can carry an icon, no separate highlight is needed.

**Counted for PoE 2** on 2026-12-23, on one real install. The game already gives an icon to many of these objects, some through the object they extend:

| Encounter | With an icon | Without, for example |
|---|---|---|
| Strongboxes | 24 of 29 | Some unique ones |
| Delirium | 11 of 14 | Helper objects |
| Vaal Temple | 17 of 28 | Pedestal crystals |
| Expedition | 11 of 33 | Helper objects |
| Abyss | 9 of 53 | The chests that appear |
| Breach | 7 of 26 | Helper objects |
| Ritual | 1 of 5 | Blood pool, blocker |

So an object can carry an icon, which answers the question for #77. For PoE 2, first look in the game which encounter is really missing on the map: this may be a few chests, and `louder-icons` may be what players want.

**The four encounters of #62**, counted on 2026-12-23 by reading the `.ot` files of PoE 1 (Steam, updated 12 Dec) and PoE 2 (standalone, updated 23 Dec), without writing. An object counts as marked when it or a file it extends has a `MinimapIcon`:

| Encounter | PoE 1 | PoE 2 |
|---|---|---|
| Ritual altar | `ritualruneinteractable` marked | `ritualruneinteractable` and the act altars marked |
| Breach | `breachobject` marked | `breachobject` marked |
| Delirium mirror | `affliction/afflictioninitiator` marked | `delirium/deliriuminitiator` marked |
| Expedition detonator | `expeditiondetonator` marked | `expeditiondetonator` and the boss entrances marked |

Without an icon are only helpers: rune lights, fuses, controllers. So by the rule above, `league-icons` would add no icon for these four in either game. Before building it, look in the game why players miss them: the icon may be too small, hidden by a patch, or shown only nearby. If it is the look, `louder-icons` is the feature.

### `problem-report`: one click for a useful report

**Story.** As a player with a problem I want to send what is needed without searching for log files.

Rules and tests: [requirements.md](requirements.md#part-9-after-an-update-and-when-something-goes-wrong).

### `folder-search`: find a folder by name

**Story.** As a player I want to keep the effect of one skill, without knowing its path.

**Not included.** A list from skill names to folders. The upstream author declined it in #40, because nobody knows which file belongs to which skill.

Rules and tests: [requirements.md](requirements.md#part-9-after-an-update-and-when-something-goes-wrong).

### `find-bad-patch`: find the patch that breaks the game

**Story.** As a player whose game crashes or looks wrong, I want to find the cause without trying up to 18 patches one by one.

**Problem.** In #48 the user tested the patches one by one to find that Camera caused a white screen. #59 and #68 report a game that does not start or crashes, and got the same answer: verify the game files and apply again.

**Flow**
1. The user clicks "Something wrong in the game?" The app first says: verify the game files, then apply again. Many cases end here.
2. If not, the app takes all patches out once, to see if PoeRedux is the cause. Then it applies half of the selected patches and asks: "Start the game. Is the problem still there?" Yes, No or Stop.
3. It repeats with the half that is left. With 18 patches this takes about 5 rounds.
4. A last round without that patch confirms it. The app names it and offers to leave it off.

Rules and tests: [requirements.md](requirements.md#part-9-after-an-update-and-when-something-goes-wrong).

## Later

### `profiles`: save, switch and share settings

**Story.** As a player I want to keep several sets of patches and give one to a friend.

Rules and tests: [requirements.md](requirements.md#part-11-the-routine-after-each-update).

Evidence is thin: #23 and #43 only.

### `mute-sounds`: silence chosen sounds

**Accepted when** a chosen group, such as the goblin troupe of #16, is silent, and warning sounds of bosses are not. It would be a new patch for both games. #60 also asks for it to gain speed; nobody has measured that.

### `quick-apply`: apply again with one click

**Story.** As a player I want to apply my saved settings after an update without opening the window.

Rules and tests: [requirements.md](requirements.md#part-11-the-routine-after-each-update).

**Not included.** Running at Windows start, or by itself after an update.

Evidence is thin: #55 asked to remember the selection so that applying again is quick, and that part exists. Build it after `reapply-notice` has been used for a release.

### `atlas-highlight`: mark chosen maps on the PoE 2 Atlas

**Accepted when** maps picked from a searchable list stand out on the Atlas at every zoom level, and others look as before.

**Do not start yet.** A contributor said in #76 that they will open a pull request upstream. Wait for it, and review that instead.

### Ideas that need an owner first

They came up on 2026-12-23. Nobody has asked for them in the issues that were read, and they have no rules yet.

| Idea | What to settle first |
|---|---|
| Backups on another drive | What happens when that drive is away, or the folder changes while a game is patched. `backup-size` first shows how much room it is about |
| Data beside the exe, for a portable copy | The same game could then have two backups that do not know each other. `InstallMark` must cover that |
| Delete backups of games that are gone | A drive that is away looks the same as a deleted game. Deleting would then lose the only originals |
| The whole app by keyboard | Goes with `spoken-status`: one order of the focus, and a focus that can be seen |

## Not planned

| Request | Why |
|---|---|
| A route line to a target (#62) | It needs the player's position while playing. PoeRedux only edits files and should not read the running game. |
| Hide only my own or only my party's effects (#60) | All players use the same files. The upstream author calls it impossible. |
| Remove terrain (#12) | High risk of hiding walls and doors, for one request. |
| Delete textures or shaders to save space | Nobody asked; it came up when a real install was read. High-quality textures take 81 of its 145 GiB, but whether the game needs them at low settings is unknown, and the launcher may download them again. |

## Measuring success

The app collects nothing, and this roadmap does not change that. Use what is public:

- Issues about a missing game file or a silent update, per release. The target is none within two releases after `find-game` and `reapply-notice`.
- Downloads per release, from GitHub, only as a trend.

## Decisions for the owner

1. **Which project is this for?** Answered in part on 2026-12-23: the app updates itself from the fork, `runninghorseq/FugaPoeRedux`. Problem reports go there too, once issues are turned on. The issues read for this roadmap still belong to upstream. If features should reach its users, agree on them there first and send pull requests; its author invites that in #76.
2. **Account risk.** The owner said on 2026-12-22 that the game's terms allow changing its files. The terms were not read for this roadmap, and the README does not mention the subject yet.
3. **Who tests in the game?** Answered on 2026-12-22: the owner does. `corpse-boss-revive`, `effect-presets` and `league-icons` depend on it.
