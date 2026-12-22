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
| **Now** | `effect-presets` | Dangerous effects are hidden | S |
| **Built** | `reapply-notice` | An update undoes patches without a word | M |
| **Now** | `find-game` | The game file is hard to find | M |
| **Now** | `corpse-boss-revive` | A boss can be invisible | S |
| **Next** | `apply-preflight` | Errors do not say what to do | M |
| **Next** | `league-icons` | League encounters are easy to miss | M |
| **Next** | `problem-report` | Reports lack what is needed to fix them | S |
| **Next** | `folder-search` | Kept folders need paths nobody knows | M |
| **Next** | `find-bad-patch` | Finding the patch that breaks the game is manual | M |
| **Later** | `profiles` | Settings cannot be shared or switched | M |
| **Later** | `mute-sounds` | Some sounds annoy | M |
| **Later** | `quick-apply` | Applying again after each update takes several steps | S |
| **Later** | `atlas-highlight` | Wanted maps are easy to scroll past | L |

Sizes compare the features with each other. They are guesses until someone looks at the game files.

"Now" puts safety and trust before new patches: a new patch is worth little to someone whose patches silently stopped working.

## Now

### `effect-presets`: choose how much to hide

**Story.** As a player I want to hide clutter but still see what can kill me, without learning folder paths.

Effects and Particles each get three choices above the kept folders:

| Choice | Keeps |
|---|---|
| Clean | Today's default folders |
| Safe | The default, plus all monster and boss effects |
| Custom | Whatever the user edited |

**Accepted when**
- One click switches both the list and the row summary. Editing the list changes the choice to Custom.
- Settings saved by an older version load unchanged, as Clean or Custom.
- With Safe, the effects named in #71 show in both games: elemental circles, chaos projectiles, stormcaller runes and volatiles.
- The panel says that Safe costs frames per second.

**Start from.** A user in #71 reports that keeping `metadata/effects/spells/monsters_effects` and `metadata/monsters/monstermods` works. This is one report, not a test.

**Open.** Should new users start on Safe? Recommended, if it is still clearly faster than no patch. Measure first.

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

**Depends on** [`backup-per-install`](requirements.md): offering several installs makes sharing one backup more likely.

**Story.** As a Steam user I want the app to find my game, because I have no `Content.ggpk` and do not know what `_.index.bin` is.

**Accepted when**
- With an empty path, the app looks for Steam, Epic and standalone installs of the selected game, including Steam libraries on other drives.
- One result is filled in. Several are offered as a list that names the launcher. None leaves today's hint.
- A path the user chose is never replaced.
- It only reads, only looks in known places, and does not scan drives.

### `corpse-boss-revive`: keep revived bosses visible

**Story.** As a player I must see the boss I am fighting.

#74 reports that Kulemak is invisible in his second phase. The reporter suspects Corpses but did not test it.

**Accepted when**
- The cause is confirmed in PoE 2 with only Corpses on, and then with it off.
- Kulemak stays visible in every phase, and ordinary bodies still vanish.
- Other bosses that die and return are listed and checked, in both games.

**Risk.** It needs a PoE 2 character who can reach him. If Corpses is not the cause, close this and open a new entry.

## Next

### `apply-preflight`: check before writing

**Story.** As a player I want to be told what is wrong and what to do, before anything changes.

**Accepted when**
- Before Apply and Restore, the app checks that the game is closed, the files can be written, the drive has room, and the bundles in use exist.
- Each failure is one sentence with the next step, such as "Close Path of Exile 2, then apply again."
- A failed check leaves game files and backups unchanged.
- The exception text goes to the log, not the status bar.

### `league-icons`: encounters on the minimap

**Story.** As a player I want to see Ritual altars, Breaches, Delirium mirrors and Expedition detonators on the map (#62).

**Accepted when**
- Monster Icons has a switch and an icon for each encounter, in a section of its own, off by default.
- An icon goes away when the encounter is finished.
- Encounters the game already marks do not get a second icon.
- Only encounters that exist in the selected game are listed.

**Start from.** `MonsterIcons.Objects.cs` already does this for Breach and Delve chests.

**Check first.** Whether this also covers the Vaal Temple encounters of #77. If the object can carry an icon, no separate highlight is needed.

### `problem-report`: one click for a useful report

**Story.** As a player with a problem I want to send what is needed without searching for log files.

**Accepted when**
- After an error, a button copies a report: app version, game, install type, selected patches, options, and the last log.
- The Windows user name and folder names above the game folder are removed.
- The user sees the text before sending it, and the app never sends it by itself.

### `folder-search`: find a folder by name

**Story.** As a player I want to keep the effect of one skill, without knowing its path.

**Accepted when**
- Typing "ritual" in Effects or Particles lists the matching folders of the installed game, with the number of files in each. A click keeps the folder.
- It works while the game runs and changes no game file.

**Not included.** A list from skill names to folders. The upstream author declined it in #40, because nobody knows which file belongs to which skill.

### `find-bad-patch`: find the patch that breaks the game

**Story.** As a player whose game crashes or looks wrong, I want to find the cause without trying up to 18 patches one by one.

**Problem.** In #48 the user tested the patches one by one to find that Camera caused a white screen. #59 and #68 report a game that does not start or crashes, and got the same answer: verify the game files and apply again.

**Flow**
1. The user clicks "Something wrong in the game?" The app first says: verify the game files, then apply again. Many cases end here.
2. If not, the app applies half of the selected patches and asks: "Start the game. Is the problem still there?" Yes, No or Stop.
3. It repeats with the half that is left. With 18 patches this takes about 5 rounds.
4. It names the patch and offers to turn it off and apply the rest.

**Accepted when**
- For one bad patch, the app names it in at most 5 rounds, checked with a test patch.
- If the problem stays with no patch on, or shows only with several together, it says so and does not blame one patch.
- Stop at any step brings back the user's selection, and says that Apply is needed.
- The user can close the app between rounds and continue.

**Depends on** [`backup-per-install`](requirements.md). The game must be closed for each round, so `apply-preflight` helps.

## Later

### `profiles`: save, switch and share settings

**Accepted when**
- A user can save the current patches and options under a name, switch between names, and export or import one as a file.
- An imported file never contains or changes the game path. Unknown patches and invalid values are ignored, and the user is told.

Evidence is thin: #23 and #43 only.

### `mute-sounds`: silence chosen sounds

**Accepted when** a chosen group, such as the goblin troupe of #16, is silent, and warning sounds of bosses are not. It would be a new patch for both games. #60 also asks for it to gain speed; nobody has measured that.

### `quick-apply`: apply again with one click

**Story.** As a player I want to apply my saved settings after an update without opening the window.

**Accepted when**
- `PoeRedux.exe --apply poe2` applies the saved patches of that game and closes. The app can create a desktop shortcut for it.
- It shows progress and the result. An error stays on screen until it is closed, and the exit code is not 0.
- It never starts while the window is applying, and the other way round.
- With no saved path or no selected patch it changes nothing and says why.

**Not included.** Running at Windows start, or by itself after an update.

Evidence is thin: #55 asked to remember the selection so that applying again is quick, and that part exists. Build it after `reapply-notice` has been used for a release.

### `atlas-highlight`: mark chosen maps on the PoE 2 Atlas

**Accepted when** maps picked from a searchable list stand out on the Atlas at every zoom level, and others look as before.

**Do not start yet.** A contributor said in #76 that they will open a pull request upstream. Wait for it, and review that instead.

## Not planned

| Request | Why |
|---|---|
| A route line to a target (#62) | It needs the player's position while playing. PoeRedux only edits files and should not read the running game. |
| Hide only my own or only my party's effects (#60) | All players use the same files. The upstream author calls it impossible. |
| Remove terrain (#12) | High risk of hiding walls and doors, for one request. |

## Measuring success

The app collects nothing, and this roadmap does not change that. Use what is public:

- Issues about a missing game file or a silent update, per release. The target is none within two releases after `find-game` and `reapply-notice`.
- Downloads per release, from GitHub, only as a trend.

## Decisions for the owner

1. **Which project is this for?** The issues, releases and update check belong to upstream. If features should reach its users, agree on them there first and send pull requests; its author invites that in #76.
2. **Account risk.** The owner said on 2026-12-22 that the game's terms allow changing its files. The terms were not read for this roadmap, and the README does not mention the subject yet.
3. **Who tests in the game?** Answered on 2026-12-22: the owner does. `corpse-boss-revive`, `effect-presets` and `league-icons` depend on it.
