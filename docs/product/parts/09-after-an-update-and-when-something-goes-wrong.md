# Part 9: after an update, and when something goes wrong

Five more gaps, found on 2026-12-23, and rules for three features of the roadmap. "Run" means the app's own code was run on a generated PoE 1 install.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| A game update renames a kept folder | Effects empties the files at the new place and reports a plain success. A colored mod line whose key is gone loses its color the same way | Run, for Effects and Color Mods | `gone-choices` |
| Read the result of an Apply | It is one line that is cut off at the window's edge. The rest is only in a tooltip, and the text is gone after a switch of game | Drawn at 1100 by 720; read for the switch | `full-result` |
| Send a log | Its first line said version 1.0.0.0, whatever the version. Built. A crash of the app writes nothing to it | Run for the version, read for the crash | `true-log` |
| The game updates while the app is open | The icon list is read once per path, so it stayed the old one. Built. Unique Items and Color Mods did notice the change | Read | `fresh-icons` |
| A new version of the app is out | The button says "Update 1.2.5" and opens a web page. What changed is not said | Read | `update-notes` |

| | Feature | Can hide a danger | Size |
|---|---|---|---|
| **Built** | `gone-choices` | Not any more | M |
| **Next** | `true-log` | No | S |
| **Next** | `full-result` | No | S |
| **Next** | `problem-report`, `folder-search`, `find-bad-patch` | No | S, M, M |
| **Built** | `fresh-icons` | No | S |
| **Later** | `update-notes` | No | S |

`gone-choices` comes first: the kept folders are there because the effect is the warning. `true-log` comes before `problem-report`, which would otherwise copy a wrong version.

### `gone-choices`: say when a kept folder or a colored line is gone

**As** a player who kept the effects of a boss, **I want** to know when an update moved them, **so that** I do not find out by dying.

**Rules**
- **GC-1** For each game, the app remembers which kept folders matched at least one file, and which colored lines existed. Only a choice that was there before and is not any more counts as gone. One that never matched is not reported: the defaults may name folders that a game does not have.
- **GC-2** Folders count as the patch matches them, by the start of their path, and only with the file types of that patch.
- **GC-3** After an Apply, the result is a warning: "1 folder you kept is no longer in the game: metadata/effects/boss. Its effects may be hidden." For lines: "2 colored lines are no longer in the game." After three folders it says "and 4 more".
- **GC-4** The panel marks these choices "no longer in the game" at the top, with a button to remove them. The app never removes them by itself: one that comes back works again. A line is shown by its key, because its text is gone with it.
- **GC-5** The warning comes once for each choice that went missing. The mark stays until the choice is removed or matches again.
- **GC-6** Default folders and lines are reported like the player's own. For a default, the text adds that a newer PoeRedux may know the new place.
- **GC-7** The app does not guess the new name.
- **GC-8** Only an Apply that succeeded updates what is remembered. The first one reports nothing.

**Accepted when**
- *Given* a kept folder that an Apply matched, *when* an update renames it and the player applies, *then* the result names it, and the next Apply does not repeat it.
- *Given* a default folder that this game never had, *when* applied, *then* nothing is said.
- *Given* a colored line whose key is gone, *when* applied, *then* the other lines are colored and the result counts the missing one.

**Relation.** `missing-uniques` does this for Unique Items and has the texts and the button. `new-lines` remembers the mod lines too: both use one list, and a renamed line is one gone and one new. `folder-search` helps to find the new place.

**Limit.** If only some files move out of a folder, it still matches and nothing is said.

**Built** on 2026-12-23, and not yet tried with a real game update. Choices made while building it:
- The first Apply with this version only remembers. A folder that an update moved before that is not reported.
- What was found is kept per game in `settings.json`, under `found`, so a Reset does not clear it. Two installs of one game share it, as they share the choices.
- A folder that both Effects and Particles kept is named once. The log has the full list.
- A colored line that is turned off is not watched.
- `new-lines` can use `PatchPlan.Look` to learn the keys, but needs a list of its own: this one holds only chosen lines.

### `full-result`: read the whole result

**As** a player, **I want** to read everything the app says after an Apply, **so that** I do not miss the warning at the end.

**Today**, at the window's normal size, about 120 characters fit. A result with two patches that found nothing, two missing uniques and an empty patch is cut off after the first of these.

**Rules**
- **FR-1** When a result does not fit, the status bar shows its first sentence and "Details". Details opens the whole text, with one line for each thing that needs attention.
- **FR-2** The first sentence says what was done. If something needs attention, it ends in the number: "Applied 12 of 14 patches. 3 things to look at."
- **FR-3** The text in Details can be selected and copied.
- **FR-4** The last result of each game stays available until the next Apply or Restore of that game, or until the app closes. A switch of game does not lose it.
- **FR-5** It never opens by itself and never covers Apply or Restore.
- **FR-6** Errors use the same place.

**Accepted when**
- *Given* a result with four kinds of warning, *when* the window has its smallest size, *then* the status bar shows no cut-off sentence, and Details has all four.
- *Given* a result for PoE 1, *when* the player switches to PoE 2 and back, *then* it can still be read.

**Relation.** `partial-result`, `gone-choices` and `one-bad-patch` all make the result longer. They were built before this.

**Built** on 2026-12-23. Choices made while building it:
- A result that fits in the two lines of the bar is shown whole, without Details. The window measures it.
- A patch with nothing chosen and a part that found nothing count as things to look at, although they alone are no warning.
- Details cuts no list: it names every failed patch, missing unique and lost folder. The text in the bar still does.
- After a switch of game, a new notice such as "patched files were replaced" goes before the old result. Details then has both.

### `true-log`: a log that can be trusted

**As** the person who reads a bug report, **I want** the log to say what really ran, **so that** I do not look for the fault in the wrong version.

**Rules**
- **TL-1** The first line has the version of the app, the one the update check uses, and the Windows version.
- **TL-2** Each stage of Apply and Restore is logged when it starts. After a hang or a power cut, the last line shows how far it came.
- **TL-3** For each patch, the log has the number of files it planned to change.
- **TL-4** If the app ends because of an error that it did not expect, it writes the full error to a log of its own first.
- **TL-5** At the next start, the status bar says once: "PoeRedux closed because of an error last time. The log is in the Logs folder." A notice about the game files goes first.
- **TL-6** If the crash happened during Apply or Restore, TL-5 adds: "Apply again, or restore the originals."
- **TL-7** Logs of crashes and of searches for the game do not push out the logs of Apply and Restore: the newest 20 of those are always kept.
- **TL-8** Writing a log never stops or slows a run, as today.

**Accepted when**
- *Given* app version 1.2.5, *when* a log is written by the released exe, *then* its first line says 1.2.5.
- *Given* an unexpected error made on purpose, *when* the app starts again, *then* the log has the error and TL-5 shows once.

**Built** on 2026-12-23. For TL-1: `RunLog` asked the library for its version instead of the app. For TL-5: if a notice about the game goes first, the crash is told at the next start instead.

### `fresh-icons`: the icon list follows the game

**As** a player who leaves the app open during an update, **I want** the current icons, **so that** I do not choose one that is gone.

**Rules**
- **FI-1** The icon list is read again when the game file changed since the last read, as Unique Items does.
- **FI-2** An own icon that the new list does not have stays chosen, and the picker marks it "no longer in the game".
- **FI-3** A picker that is open while the list is read again stays usable, and nothing is chosen by itself.
- **FI-4** An Apply also changes the file. Reading the icons again after it does not hold up the window.

**Accepted when** *given* an open app, *when* the game file is replaced by one with another icon, *then* the picker offers it without a restart.

**Built** on 2026-12-23, and not yet tried on a real install. `IconCatalog` compares the time of the file, as Unique Items does. The tests are in `PoeRedux.Tests/FreshIconsTests.cs`. Choices made while building it:
- The file is looked at when a panel with icons opens, and when the user comes back to the window while one is open. The app does not watch the file.
- If the file cannot be read, for example because the launcher is still writing it, the old icons stay, the picker gives the reason, and the next look tries again.
- The mark is in the picker and in the tip of the icon button. After an Apply, Monster Icons also says that the default icon is used instead, as before.

### `update-notes`: say what a new version brings

**As** a player, **I want** to see what changed before I download, **so that** I know if it fixes the patch I am waiting for.

**Rules**
- **UN-1** A click on "Update 1.2.5" shows the text of the release in the app, in the question that `self-update` asks before it downloads.
- **UN-2** The text comes with the answer of the check that is made at the start. No further request is made.
- **UN-3** It is shown as plain text. Links and pictures in it are not loaded.
- **UN-4** Below it stands: "Your choices and backups stay. You do not have to restore first." It is shown only while a test proves that for the version before.
- **UN-5** Without a text, or if it cannot be read, the click opens the page as today.
- **UN-6** The button can be hidden for one version. The next version shows it again.

**Accepted when** the text of the newest release can be read in the app without a browser, and a release without a text behaves as today.

**Relation.** Since `self-update`, the check asks the fork's releases.

**Built** on 2026-12-24, and not yet seen with a real release. Choices made while building it:
- The part of the release under "Changelog" is shown, without the steps to install by hand. A release without that heading is shown whole.
- "As today" in UN-5 is the question of `self-update` without a text. A release whose file cannot be checked still opens the page (SU-2).
- "Hide this version" is in the question. "Check for a new version" in the menu brings the button back, and a patch that needs the new version still offers it (KO-1).
- The text is in the language of the release, which is English.
- The proof for UN-4 is a test with a backup as 1.2.4 wrote it. After each release that changes the backup, write the format of the version before into it.

### `problem-report`: one click for a useful report

From the [roadmap](../roadmap.md), where #50, #61, #69 and #70 are the reason.

**As** a player with a problem, **I want** to send what is needed, **so that** I am not asked for it one piece at a time.

**Rules**
- **RP-1** "Copy report" shows after an error, and always in the details of `full-result`.
- **RP-2** The report has: app version, Windows version, game, launcher if known, `Content.ggpk` or `_.index.bin`, the patches that are on, their options as far as they differ from the defaults, the number of patched files, and the newest log of an Apply or Restore of this game.
- **RP-3** Everything above the game's own folder is replaced by `…`, and the Windows user name by `<user>`, also inside error texts. Backup paths in errors contain it.
- **RP-4** The player sees the whole text and copies it with a second click. The app never sends it.
- **RP-5** A log over 200 lines is cut in the middle, and the report says so.
- **RP-6** A second button opens the page for a new issue, without filling anything in: the player pastes the text.

**Accepted when**
- *Given* an error whose text names a backup under `C:\Users\Ann`, *when* the report is made, *then* "Ann" is nowhere in it.
- *Given* a report from another person, *then* the choices can be set up again from it by hand, without a question back.

**Depends on** `true-log` for the version. **Decided on 2026-12-23:** the button of RP-6 opens this project, not the original one.

**Built** on 2026-12-23. Choices made while building it:
- RP-6: the button opens the project that the update check asks, `runninghorseq/FugaPoeRedux`. Both use `GitHubUpdateChecker.Owner`. Issues must be turned on there.
- RP-1: a crash that is told at the next start offers a report too, and the report then has the log of the crash.
- RP-3: the folder under `Users` is hidden whatever its name is, and the user name also outside of paths, as a whole word. The place of the game is also hidden for the game file that the log names.
- RP-2: the launcher is told by the path: `Content.ggpk` is the standalone client, `steamapps` is Steam, a folder `.egstore` is Epic.

### `folder-search`: find a folder by name

From the [roadmap](../roadmap.md), where #40, #45 and #75 are the reason.

**As** a player, **I want** to type "ritual" and choose, **so that** I do not need a path that nobody knows.

**Rules**
- **FS-1** The box for a new folder in Effects, Particles and Microtransactions also searches. Several words must all be in the path. Capitals and `\` do not matter.
- **FS-2** Only folders that hold files of the patch's types are listed, each with their number, for example "metadata/effects/environment/league_ritual, 41 files".
- **FS-3** The number is what keeping the folder really keeps. A kept path also covers longer names, so `…/boss` keeps `…/boss_room` as well, and the row says so.
- **FS-4** Folders that are already kept are marked, also when a folder above them is what keeps them.
- **FS-5** Folders of another patch, such as shop effects in Effects, are not listed.
- **FS-6** At most 100 are shown, the ones with the shortest path first, with the number of the others.
- **FS-7** A full path can be typed as today, also one that the game does not have.
- **FS-8** The list is read once in the background, from the index alone. The game may be running, and no file of it changes.

**Accepted when**
- *Given* the running game, *when* "ritual" is typed, *then* the folders appear, and a click keeps one.
- *Given* a kept folder with 41 files in the list, *when* applied, *then* exactly these 41 hold their originals.

**Built** on 2026-12-23. Choices made while building it:
- FS-8: the game is read when the player first searches, not when the panel opens. In PoE 2 with the game running this took 10 s, and each search after it 20 ms. Apply and Restore wait for the read, which has the game file open.
- FS-3: the number is of files that the patch looks at. A few `.ao` files have nothing to hide and look the same either way.
- A folder that has files of Effects and of Particles shows both numbers. The box "Also in" counts for a click in the list too.
- The search stays open after a click, so that several folders can be chosen.

**Relation.** `hide-only` uses the same search for its own list.

### `find-bad-patch`: find the patch that breaks the game

From the [roadmap](../roadmap.md), where the steps are described. #48, #59 and #68 are the reason.

**As** a player whose game crashes, **I want** to be led to the cause, **so that** I do not try 18 patches one by one.

**Rules**
- **FB-1** The first step is always: verify the game files, apply again, and try. The search starts only if the problem is still there.
- **FB-2** Then all patches are taken out once. If the problem stays, the app says that it is not PoeRedux, and ends.
- **FB-3** After that, each round applies half of the patches that are still suspected. The player answers "Problem is there", "Problem is gone" or "Not sure". "Not sure" repeats the round.
- **FB-4** When one patch is left, a last round applies all the others. Only if the problem is gone does the app name the patch and offer to leave it off.
- **FB-5** If the last round still shows the problem, the app says that more than one patch is involved, and names none.
- **FB-6** The player's choices are saved before the first round and are not changed by any round. Stop, at any point, shows them again and says that Apply is needed.
- **FB-7** The search goes on after the app was closed. The status bar says which round it is.
- **FB-8** While it runs, the patches and options cannot be changed, and Restore stays possible: it ends the search.
- **FB-9** If the game was updated between two rounds, the search starts over and says why.
- **FB-10** A patch with nothing chosen is left out from the start.

**Accepted when**
- *Given* one bad patch among 18, *then* it is named after at most 5 rounds of FB-3, in every one of the 18 places.
- *Given* a problem that needs two patches together, *then* no patch is blamed alone.
- *Given* a stop or a closed app in any round, *then* the choices are those from before.

**Relation.** Each round is an ordinary Apply, so the backup rules hold. `apply-preflight` tells the player to close the game in each round.

**Built** on 2026-12-23, and not yet tried in a real game. Choices made while building it:
- One more kind of round than in the rules. When the last patch is left only because the other half was fine, it is tried alone first. Without that, a problem that needs two patches would be blamed on one of them, because leaving out either makes it go away.
- An answer writes the next round at once. If that fails, as when the game is still open, the panel offers the round again.
- Before each answer counts, the app looks at the game. After an update the search starts over (FB-9). When the launcher put its own files back, the same round is applied again.
- A patch that finds nothing in the game or fails in the first round is no suspect.
- Delete backup is off during a search, because the rounds need the backup.
- The link shows only while the game is patched and no error or question is in the status bar.
