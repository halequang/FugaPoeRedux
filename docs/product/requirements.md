# Requirements

Features that close gaps in how the app works today: six about backups and runs, six about [choosing, a new league and leaving](#part-2-choosing-patches-a-new-league-and-leaving), six about [patches that cannot do their job](#part-3-when-a-patch-cannot-do-its-job), six [around the game file](#part-4-around-the-game-file), and five about [getting the app and understanding it](#part-5-getting-the-app-and-understanding-it). A [last part](#part-6-the-roadmaps-next-features-in-detail) gives rules to four features of the roadmap. What players asked for is in [Part 7](#part-7-what-players-asked-for), and four gaps in the window and its options are in [Part 8](#part-8-seeing-it-reaching-it-and-doing-it-once). [Part 9](#part-9-after-an-update-and-when-something-goes-wrong) is about game updates and finding faults, and [Part 10](#part-10-originals-that-can-be-trusted) about two ways to lose originals without a word. [Part 11](#part-11-the-routine-after-each-update) is about the routine after each update. [Part 13](#part-13-a-kept-effect-that-is-still-hidden) is about kept effects that stay half hidden. What to build first, from all of them, is in [Build order](#build-order). The [roadmap](roadmap.md) starts from what users ask for; this starts from what the app does, checked on 2026-12-22 by running the real code on generated installs or by reading it. Nobody has reported these gaps in the upstream issues that were read, so how often they happen is unknown. [Part 12](#part-12-when-writing-the-game-stops-half-way) has two about a run that stops while the game is written, and [Part 14](#part-14-what-a-real-install-showed) has four from reading a real PoE 2 install. [Part 15](#part-15-knowing-before-it-matters) has five about finding a problem before it costs something. [Part 16](#part-16-what-players-see-in-the-game) has three about what players see in the game. [Part 17](#part-17-what-players-look-for-and-proof-that-it-works) has two: what they look for, and one session to prove the patches. [Part 18](#part-18-more-speed-with-a-number) has two about the frame rate. [Part 19](#part-19-names-instead-of-paths-and-less-in-each-others-way) has three: names for kept folders, fewer merge conflicts, and less waiting. [Part 20](#part-20-the-app-updates-itself) lets the app update itself. [Part 21](#part-21-the-new-design) turns the new design into features. Its logs, and what to do when the game crashes, are in [logs-and-crashes.md](logs-and-crashes.md).

Rules are numbered so that tests can name them. "Install" means one game file: a `Content.ggpk` or an `_.index.bin`.

## Build order

One list for all parts and the [roadmap](roadmap.md), written on 2026-12-22. It is a proposal, and the owner decides. Features that are not in it wait until someone asks for them.

| | What | Why now |
|---|---|---|
| 1 | **Test the branch on Windows** with copies of real installs, with the list of `play-check` | Only the tests have run there, on GitHub. Start with `wrong-game`: with a real file of each game, Apply must be available |
| 2 | `trusted-download`, `game-check` | Before the next release. `start-check` is built and needs a try on a clean Windows, `small-screens` on a small one, and `safe-release` in a test repository |
| 3 | `find-game`: built, needs a look on a PC with each launcher | The most reported problem: #10, #14, #32, #42 |
| 4 | `keep-together`: built, needs the count for PoE 1 and a look in the game. `delirium-own-switch`: built, needs a look in the game. `effect-presets`: built, needs a look in the game. `corpse-boss-revive`: built, needs the fight with Kulemak. `gone-choices`: built, needs a real game update | Players die to what they cannot see: #71, #74. The first three change the same lists. `effect-presets` and `corpse-boss-revive` need the owner to play: the test for `corpse-boss-revive` is in its section |
| 5 | `right-advice` and `security-block`: built. Then `apply-preflight` | Errors that do not say what to do. They share their texts, and a rule with `one-bad-patch` |
| 6 | `undo-reset`, then `save-choices` | In this order: once choices are saved at once, a wrong Reset is too |
| 7 | `one-window`: built | Small, and `quick-apply` needs it |
| 8 | `self-update`: built, needs two published releases of the fork | Every later fix reaches players with one click |
| 9 | [Part 21](#part-21-the-new-design), from `two-languages` on | The owner wants the new design. Release what is built first: this changes every part of the window |

## Today's process and where it breaks

| Step | What happens today | Gap | How it was found | Feature |
|---|---|---|---|---|
| Choose a file | One backup was kept per game, whatever the file | A second install shared it: originals were lost, patches stacked. Built | Run | `backup-per-install` |
| Choose patches | The row shows the switch, not what is in the game | The user cannot tell what is applied | Read | `applied-state` |
| Apply | It runs to the end | It cannot be stopped, and the window cannot be closed | Read | `cancel-apply` |
| Delete backup | The dialog warns about Restore only | The next Apply takes patched files for originals | Run | `lost-backup-guard` |
| Open the app | A damaged backup list turns Restore off | The originals are still in the archive, but out of reach | Run | `backup-repair` |
| Open the app | Damaged settings are replaced by defaults | The user was not told. Built | Read | `settings-recovery` |

## Order

`backup-per-install` comes first: it is the only gap that loses originals during normal use, and `find-game` would make it more likely by offering several installs. `lost-backup-guard` and `backup-repair` build on its backup format. The other three are independent.

| | Feature | Loses data today | Size |
|---|---|---|---|
| **Now** | `backup-per-install` | Yes | L |
| **Built** | `lost-backup-guard` | Not any more | M |
| **Next** | `backup-repair` | No, but it looks that way | M |
| **Next** | `applied-state` | No | M |
| **Later** | `cancel-apply` | No | M |
| **Built** | `settings-recovery` | Settings only; a copy is kept | S |

---

### `backup-per-install`: each install has its own backup

**As** a player with the game on Steam and in the standalone client, **I want** each to be patched and restored by itself, **so that** one never damages the other.

**Today**, with a patch that adds one digit to a file that holds `a`:

| Steps | Expected | Actual |
|---|---|---|
| Apply on 1, Restore on 2, Restore on 1 | 1 holds `a` | 1 holds `a1`, and the backup is gone |
| Apply 1 on 1, 2 then 3 on 2, 4 on 1 | 1 holds `a4` | 1 holds `a14` |
| Apply on 1, open 2, never patched | No notice | `reapply-notice` says files were replaced |

**Rules**
- **BI-1** A backup belongs to one install, known by the full path of its game file. Case and slash direction do not matter.
- **BI-2** Apply, Restore, Delete backup, the patched count and the replaced-files notice use only the backup of the selected install.
- **BI-3** An existing backup without an install is given to the selected install only if at least one file it lists as patched still comes from PoeRedux's bundles there. Otherwise it is kept, and not used.
- **BI-4** When no backup matches the path, but one exists whose game file is gone, the game may have moved. If BI-3 also holds, the app uses that backup and records the new path.
- **BI-5** No backup is deleted except by Restore or Delete backup on its own install.

**Accepted when**
- *Given* two patched installs, *when* one is restored, *then* it holds its originals, and the other keeps its patches and can still be restored.
- *Given* a backup from 1.2.4, *when* the new version opens the same install, *then* Restore returns every original.
- *Given* a patched install that was moved to another drive, *when* its new path is chosen, *then* Restore works.
- *Given* an unpatched second install, *when* it is chosen, *then* no notice shows and Restore is off.

**Not included.** Patch settings per install: they stay per game.

**Built** on 2026-12-22, and not yet tried on real installs. Choices made while building it:
- The first install keeps its backup where 1.2.4 has it, with the path added, so 1.2.4 can still read it. Further installs use the folders `poe1-2`, `poe1-3` and so on, which older versions do not see.
- "Comes from PoeRedux's bundles" was not enough for BI-3 and BI-4: originals that were put back are there too. One file must also hold bytes that the backup says were written.
- If the chosen game holds patched files that belong to the backup of another path, Apply stops and names that path. This happens with a copy of a patched game folder, or the same game under another path.

**Risk.** An older version still shares its one backup between installs. The release notes must say not to go back while two installs are patched.

### `lost-backup-guard`: never take a patched file for an original

**As** a player who deleted the backup, **I want** to be stopped before I patch over patched files, **so that** I can still get a clean game.

**Today:** Apply, Delete backup, Apply gives `a11`. Restore then returns `a1` and reports success.

**Rules**
- **LB-1** Delete backup removes the originals, but keeps the list of files and the hashes PoeRedux wrote.
- **LB-2** Before Apply writes, it looks for files whose bytes match such a hash and have no original. If there are any, nothing is written.
- **LB-3** The message is: "{count} files are still patched and have no backup. Verify the game files in your launcher, then apply again."
- **LB-4** Once the game has replaced a file, its entry is dropped.
- **LB-5** The Delete backup dialog adds: "You will have to verify the game files before you can apply patches again."

**Accepted when**
- *Given* a patched install without a backup, *when* the user applies, *then* LB-3 shows and no file changes.
- *Given* the same install after Verify integrity, *when* the user applies, *then* it works and backs up clean originals.
- *Given* a restored install, *when* the user applies, *then* it works. Restored originals also live in PoeRedux's bundles, so the bundle name alone must not decide.

**Open.** Should Delete backup be off while files are patched? That is simpler and safer, but takes away a way to free disk space. Recommended: keep it, with LB-5.

**Built** on 2026-12-22 as recommended, and not yet tried on a real install. Choices made while building it:
- LB-2 is stricter than written. A listed file that comes from PoeRedux's bundles counts as patched unless it holds its known original, whatever its hash.
- The same guard works when an archive was deleted by hand. Restore then puts back what it can, and the rest stays listed. Deleting the whole backup folder cannot be noticed.
- Objects PoeRedux added stay in the game while a patched file without an original may use them.
- The status bar says "2 files patched, no backup" until the files are verified.
- Version 1.2.4 ignores the list that is left, so it can still stack patches.

### `backup-repair`: use the originals when the list is damaged

**As** a player whose backup list was damaged, **I want** Restore to work anyway, **so that** I do not have to download the game files again.

**Today:** the status bar says "Backup unreadable", Restore is off, and Apply stops with a JSON error. In a run with the list removed by hand, Restore returned the original from the archive.

**Rules**
- **BR-1** The app keeps the previous list when it saves a new one. If the current one cannot be read, it uses the previous one.
- **BR-2** If neither can be read, it rebuilds the list from the archives.
- **BR-3** A rebuilt list has no hashes, so it cannot tell an update from a patch. Before Restore, the app says that files the game updated since may be put back to an older version, and offers to cancel.
- **BR-4** The damaged file is kept, renamed, for a bug report. It is never overwritten or deleted by a repair.

**Accepted when**
- *Given* a damaged list and a good previous one, *when* the app opens, *then* Restore is on and returns every original.
- *Given* two damaged lists, *when* the user confirms BR-3, *then* Restore returns every original in the archives.
- *Given* a damaged archive, *when* the user restores, *then* the files that cannot be restored are counted in the result, and the others are restored.

### `applied-state`: show what is in the game now

**As** a player, **I want** to see which patches are in the game and which changes still wait, **so that** I know whether to apply.

**Rules**
- **AS-1** After a successful Apply, the app remembers for that install which patches it applied, with their options.
- **AS-2** A row whose switch or options differ from that shows "not applied yet". A row that matches shows nothing new.
- **AS-3** The Apply button is highlighted only when something waits, but always works: applying again is how patches return after an update.
- **AS-4** With files replaced by the game, every applied patch counts as waiting.
- **AS-5** Restore clears what was remembered. A failed Apply does not change it.
- **AS-6** A patch that found nothing to change is not remembered as applied.

**Accepted when**
- *Given* Camera applied at 2.4, *when* the zoom becomes 3.0, *then* Camera waits, and going back to 2.4 clears it.
- *Given* a first start after updating the app, *when* patches from the old version are in the game, *then* no row makes a claim until the next Apply.

**Depends on** `backup-per-install`.

### `cancel-apply`: stop a run

**As** a player who chose the wrong patch, **I want** to stop, **so that** I do not wait for the end.

**Rules**
- **CA-1** While files are checked or written, the Apply button becomes Cancel.
- **CA-2** Cancel leaves the game exactly as it was before the run. The code already does this when a run fails before the index is saved.
- **CA-3** While the index is saved, Cancel is off: stopping there could damage it.
- **CA-4** Closing the window during a run asks "Stop and close?" Where CA-3 applies, it says to wait instead.
- **CA-5** The result says "Stopped. No game file was changed."

**Accepted when**
- *Given* a run in each stage before saving, *when* it is cancelled, *then* every file under `Bundles2` is unchanged and the next Apply works.
- The run stops within 2 seconds.

**Check first.** CA-2 is tested for `_.index.bin` only. `Content.ggpk` writes into the game's one file as it goes, so its behavior must be tested before Cancel is offered there.

**Built** on 2026-12-23. What was checked first: a stopped run leaves every file in a generated `Content.ggpk` as it was too, and stopping again and again does not make it grow. Choices made while building it:
- The run can be stopped until the archive with the new originals has its final name. From there it goes on to its end, and the result says what was applied.
- Cancel does nothing for the first 0.6 seconds, because the second click of a double click on Apply would land on it.
- Restore can be stopped too. "Remove PoeRedux's files" cannot: it restores several installs one after the other, and "no game file was changed" would not be true.
- A stopped round of `find-bad-patch` is offered again.
- On a generated game with 40,000 files, a run stopped in less than 0.3 seconds in every stage. Opening a real index and reading its paths cannot be interrupted, and how long that takes was not measured.

### `settings-recovery`: say when settings were lost

**As** a player whose settings file was damaged, **I want** to be told, **so that** I do not apply defaults by mistake.

**Rules**
- **SR-1** If the settings cannot be read, the status bar says: "Your settings could not be read, so the defaults are used. The old file was kept."
- **SR-2** If a saved value is not valid, only that option goes back to its default, as today, and the log names it.
- **SR-3** The notice shows once. It gives way to an error, but not to the replaced-files notice, which waits for it.

**Accepted when**
- *Given* a damaged file, *when* the app opens, *then* SR-1 shows and the copy exists.
- *Given* no file, as on a first start, *when* the app opens, *then* no notice shows.

**Built.** Once means once per start: while the player changes nothing, the damaged file stays and the next start says it again. The notice goes with the player's first change, and a notice about replaced files then takes its place. A file that is empty, holds no object or has a name twice counts as damaged too. The log that names a value is `settings` in the Logs folder (`SavedValue`, `AppSettings.Ignored`). What the app notes for itself, such as the state of the last Apply, is left out without a line.

---

## Part 2: choosing patches, a new league, and leaving

Six more gaps, found on 2026-12-22 by following a player from the first start to uninstalling.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Choose patches | "All on" in EFFECTS also turns on Black Screen, which the app calls "for tests only" | Read | `all-on-safe` |
| Apply | A patch with nothing chosen in it warned "wrong game or outdated PoE Redux". Built | Run, for Unique Items, Environment and Color Mods | `nothing-chosen` |
| Choose lines and items | Each of the filtered Color Mods lines or unique items is switched one by one | Read | `bulk-select` |
| New league | New mod lines appear in the list uncolored, and nothing points to them | Read; #46 and #57 ask for missing lines | `new-lines` |
| Leave | Deleting the exe leaves the game patched and the backups on disk; the README does not say so | Read | `leave-clean` |
| First start | Every patch is off, with no hint where to begin | Read | `starter-set` |

| | Feature | Size |
|---|---|---|
| **Built** | `all-on-safe` | S |
| **Built** | `nothing-chosen` | S |
| **Built** | `bulk-select` | M |
| **Built** | `leave-clean` | S |
| **Later** | `new-lines` | M |
| **Replaced** by `quick-presets` | `starter-set` | S |

The first two are small, need no game to test, and occur together: "All on" for INFO turns on Unique Items, which starts with nothing selected.

### `all-on-safe`: "All on" leaves out experimental patches

**As** a player, **I want** "All on" to give me a playable game, **so that** I do not get a black screen by accident.

**Rules**
- **AO-1** A patch can be marked experimental. Today that is only Black Screen.
- **AO-2** "All on" does not turn an experimental patch on. "All off" turns it off.
- **AO-3** The button says "All off" when every patch that is not experimental is on.
- **AO-4** An experimental patch can still be switched on by itself, and its description says that it is experimental.
- **AO-5** Saved selections stay as they are, also with Black Screen on.

**Accepted when**
- *Given* EFFECTS all off, *when* "All on" is clicked, *then* four of five are on and Black Screen is off.
- *Given* Black Screen on, *when* "All off" is clicked, *then* all five are off.

**Built.** A patch says so with `IPatch.Experimental`. The tests are in `PoeRedux.Tests/AllOnTests.cs`.

### `nothing-chosen`: say what is missing

**As** a player who turned on a patch without choosing anything in it, **I want** to be told that, **so that** I do not look for a new version or change the game file.

**Rules**
- **NC-1** A patch says whether its options leave it with nothing to do: no unique item, no switch on, no colored line.
- **NC-2** Its row then shows "nothing chosen" while the patch is on.
- **NC-3** Apply leaves such a patch out, and it does not count as "found nothing". The result adds: "Unique Items has nothing chosen."
- **NC-4** If every selected patch has nothing chosen, Apply still runs: it may have files to restore.
- **NC-5** The "wrong game or outdated" warning stays for a patch that had something to do and found no match.

**Accepted when**
- *Given* Camera and an empty Unique Items, *when* applied, *then* the result is a success for one patch, with the text of NC-3.
- *Given* the last unique item is removed after an earlier Apply, *when* applied, *then* its files are restored.

**Built** on 2026-12-22, and not yet tried on a real install. A patch says so with `IPatch.NothingChosen`; the tests are in `PoeRedux.Tests/NothingChosenTests.cs`. The result is a warning only when no patch had anything to do and no file was restored.

### `bulk-select`: change all shown lines at once

**As** a player, **I want** to search and then switch or color everything found, **so that** I do not click dozens of rows.

**Rules**
- **BS-1** Color Mods and Unique Items get an action for the rows shown now, after search and filter. It names their number: "Turn on 14 shown".
- **BS-2** Color Mods can also move the shown lines to a group, which turns them on, as moving one line does today.
- **BS-3** Rows that are not shown never change.
- **BS-4** The last bulk action can be undone until the next change, the next Apply, or a switch of game.
- **BS-5** The action is off when no row is shown.

**Accepted when**
- *Given* a search that shows 14 of 300 lines, *when* they are moved to Dangerous, *then* exactly those 14 changed, and Undo brings back each line's own group and switch.
- *Given* the filter "Selected", *when* all shown are turned off, *then* the list is empty and Undo is still there.

**Built** 2026-12-23. `BulkViewModel` holds the actions and the undo for both panels. "Turn off" stands beside "Turn on 14 shown" without its own number, to fit the panel; a screen reader gets the number. A search or a filter does not end the undo, any other change in the panel does. A failed Apply keeps it.

### `leave-clean`: remove PoeRedux without leftovers

**As** a player who stops using the app, **I want** my game and disk as they were, **so that** nothing stays behind.

**Rules**
- **LC-1** The README gets a section "Removing PoeRedux": restore each game, then delete the exe and `%LOCALAPPDATA%\PoeRedux`, in that order. This can be done at once, before the rest.
- **LC-2** The app offers "Remove PoeRedux's files". It lists each install that is still patched, and restores them one after the other.
- **LC-3** Backups are deleted only for installs whose Restore succeeded. If one fails, its backup, the settings and the logs stay, and the app says which one it was.
- **LC-4** Settings and logs are deleted last, after a question that names the folder.
- **LC-5** It does not delete the exe, and says so.

**Accepted when**
- *Given* two patched installs, *when* both restore, *then* both hold their originals and the folder is gone.
- *Given* one install that is open in the game, *when* the user removes, *then* the other is restored and nothing of the open one is deleted.

**Built** on 2026-12-23, in the menu "…" beside Minimize. Only files that PoeRedux makes are deleted: with a file of the player in it, the folder stays. A game whose file is not found counts as not restored, so after deleting a game its backup has to be deleted by hand. The lock file of the running app and the empty folder go when the window has closed.

**Depends on** `backup-per-install` for LC-2 and LC-3.

### `new-lines`: point to what a league added

**As** a player in a new league, **I want** to see which mod lines are new, **so that** I can color the dangerous ones before I meet them.

**Rules**
- **NL-1** For each game, the app remembers the keys of the mod lines it has listed.
- **NL-2** Lines not seen before are marked "New", and the filter gets "New".
- **NL-3** The first list ever read marks nothing: everything would be new.
- **NL-4** Marks go away when the user clicks "Mark as seen", not by opening the panel.
- **NL-5** A new line is never colored by the app itself. Its group is a judgment for a person.

**Accepted when**
- *Given* a remembered list, *when* the game adds three lines, *then* exactly three are marked, and still are after a restart.
- *Given* a line that was removed and comes back, *then* it is not new.

**Open.** Should Unique Items do the same? Only if players ask.

### `starter-set`: a first choice for new users

**Closed on 2026-12-23.** `quick-presets` takes its place.

**As** a new user, **I want** a sensible start, **so that** I see a result before I learn 18 patches.

**Rules**
- **SS-1** Shown only when the user never changed the selection for that game, which the settings already record.
- **SS-2** One line above the patches: "New here? Turn on a starter set", with a list of what it turns on. Nothing is turned on without a click.
- **SS-3** The set leaves out experimental patches, patches that need a choice first, and Effects and Particles until `effect-presets` has a tested Safe choice.
- **SS-4** It goes away after the click, or after any change by hand.

**Accepted when** a new user reaches a first successful Apply with three clicks after the game file is set, checked with someone who has not used the app.

**Open.** Which patches? The owner decides, as the one who plays. Suggested: Camera, Minimap, Color Mods, Environment and Monster Life Bars.

---

## Part 3: when a patch cannot do its job

Six more gaps, found on 2026-12-22 by asking what the player sees when a game update changes something a patch needs. "Run" means the app's own patch code was run on a generated PoE 1 install.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| A selected unique is no longer in the game | Apply stops for every patch. The message does not name the item, the list does not show it, and only Reset removes it, with all other choices | Run for the stop, read for the list | `missing-uniques` |
| One patch fails | No patch is applied | Run | `one-bad-patch` |
| Part of a patch finds nothing | The result is a plain success. With all 7 Environment switches on and only rain in the file, nothing was said about the other 6 | Run, for Environment and Minimap | `partial-result` |
| Reset is clicked by mistake | Every choice of that patch is gone, without a question or a way back | Read | `undo-reset` |
| A patch finds nothing | "Wrong game or outdated PoE Redux", though the app has already looked for a newer version | Read | `known-outdated` |
| Choose icons for uniques | Each item is set by itself. The patch has one icon for all, but the window cannot change it | Read | `one-unique-icon` |

| | Feature | Size |
|---|---|---|
| **Built** | `missing-uniques` | S |
| **Next** | `one-bad-patch` | M |
| **Built** | `partial-result` | M |
| **Next** | `undo-reset` | S |
| **Later** | `known-outdated` | S |
| **Built** | `one-unique-icon` | S |

`missing-uniques` is first because the player cannot get out of it without losing the other choices, and it can follow any league update.

### `missing-uniques`: a removed item does not block Apply

**As** a player whose selected unique was renamed or removed, **I want** the rest to work, **so that** one item does not cost me every patch.

**Rules**
- **MU-1** Selected items that the game does not have stay in the list, at the top, marked "not available in this game version".
- **MU-2** They can be turned off like any other item. "Remove missing" turns them all off.
- **MU-3** Apply leaves them out and marks the other items. The result adds: "2 selected uniques are not available in this game version: A, B." After three names it says "and 4 more".
- **MU-4** The app never removes them by itself: an item can come back.
- **MU-5** Names that are left out without a message today, because only their alternate art was distinct, stay without one.
- **MU-6** A unique whose model is not in the game counts as one that the game does not have.
- **MU-7** A double slash in the path of a model is read as a single one.

**Accepted when**
- *Given* Headhunter and a missing name, *when* applied with Camera, *then* both patches are in the game and the result names the missing one.
- *Given* only missing names, *when* applied, *then* the other patches are applied, and Unique Items does not say "wrong game or outdated".

**Not included.** Guessing the new name of a renamed item.

**Built** on 2026-12-22, and not yet tried on a real install. Choices made while building it:
- "Not available" replaced "not in the game", because it is also true for a unique that now shares its look with another one and cannot be told apart.
- An item turned off by itself stays in the list until the list is read again, so that a wrong click can be undone. "Remove missing" takes the items off the list.
- The list is read again when the game file changed while the app was open.

### `one-bad-patch`: one failure does not stop the others

**As** a player, **I want** the patches that work, **so that** I can play while one of them waits for a new version.

**Rules**
- **OB-1** If a patch fails while it plans its changes, it is left out as a whole, with anything it had planned. The others are applied.
- **OB-2** The result is a warning that names it, with the reason in one sentence: "Applied 4 of 5 patches. Unique Items failed: …"
- **OB-3** Files that only the failed patch changed earlier are restored, as when it is off. The result says so, because its effect is then gone from the game.
- **OB-4** Its switch and options stay as they are.
- **OB-5** A failure in reading or writing the game, the backup or the index still stops the whole run, as today.
- **OB-6** "Close the game and retry" shows only for failures that closing the game can fix.

**Accepted when**
- *Given* three patches of which the second fails after planning one file, *when* applied, *then* the game is the same as with the first and third alone.
- *Given* a failure while writing, *then* the game still loads the files it had before.

**Built** on 2026-12-23, and tried that day on a partial copy of a real PoE 1 install. The owner agreed that the failed patch goes out of the game (OB-3). Choices made while building it:
- An error of a drive, of a damaged or locked file, or of the memory is not the patch's fault and stops the run (`ErrorAdvice.IsOfPatch`). A table that the game does not have is: only the patches that need it are left out.
- The result always says "Its changes are not in the game". The backup does not record which patch changed a file, so the app cannot say whether they were there before.
- It gives the reason only when the app's own readers found it. For any other error it points to the log.

**Open.** Should a failure inside a file edit count too? It happens later, on several threads, and other patches may share the file. Recommended: no, keep stopping the run, until a report shows the need.

### `partial-result`: say what did not work

**As** a player, **I want** to know that rain is gone but fog is not, **so that** I do not think I chose something wrong.

**Rules**
- **PR-1** A patch can report parts that were on but found nothing. The first are Environment, Light, Screen Filters, Minimap and Monster Icons.
- **PR-2** The result stays a success for what worked and adds one line: "Environment: Fog and Clouds found nothing."
- **PR-3** The patch's panel shows the same at each part until the next Apply or Restore.
- **PR-4** What Monster Icons already notes, such as a removed icon that was replaced by the default one, is shown in its panel and not only in the log.
- **PR-5** Parts that are off are never reported.
- **PR-6** A part that never exists in one of the games is not offered there, so that it does not warn at every Apply.

**Accepted when**
- *Given* a file with rain only and all Environment switches on, *when* applied, *then* the other six are named.
- *Given* the unchanged files of the current version of each game, *when* applied with the defaults, *then* nothing is reported.

**Risk.** False warnings teach people to ignore the real ones. The second case must pass on real files of both games before release.

**Built** 2026-12-23. `PartReport` holds the parts of a run. The switches look at the original of each file, so a part counts as found also when another part or patch changed the same text. Nothing had to be hidden for PR-6: `game-check` found that every switch changes something in both games.

### `undo-reset`: take back a Reset

**As** a player who colored a hundred lines, **I want** to undo a wrong click, **so that** an evening's work is not lost.

**Rules**
- **UR-1** After Reset, the button becomes "Undo reset" for that patch. It brings back every option as it was.
- **UR-2** Undo is there until an option of that patch changes, the game is switched, or the app closes.
- **UR-3** Reset is off when everything is at its default.
- **UR-4** There is no question before Reset. Undo replaces it.

**Accepted when** *given* own colors, moved lines and chosen uniques, *when* they are reset and undone, *then* the saved settings are the same as before.

**Together with** `bulk-select`, whose BS-4 needs the same undo.

### `known-outdated`: say if a new version can help

**As** a player whose patch found nothing, **I want** to know whether to update or to wait, **so that** I do not search for a version that does not exist.

**Rules**
- **KO-1** If a newer version exists: "Atlas Fog found nothing. Version 1.2.5 is out: update." The text links to it.
- **KO-2** If this is the newest version: "Atlas Fog found nothing. No newer version is out yet."
- **KO-3** If the check failed or is not done: today's text.
- **KO-4** It uses the check made at the start. Apply never waits for the network.

**Accepted when** each of the three answers gives its text, tested without a network.

**Depends on** `nothing-chosen`: a patch with nothing chosen must not send people to look for updates.

**Built** on 2026-12-23. The link is a button, "Update", in the status bar. A newest release without a version number in its tag gives today's text: nobody knows if it is newer.

**Open.** The check asks the upstream project. A version built from a fork would point to upstream's releases; see the roadmap's first decision.

### `one-unique-icon`: one icon for all chosen uniques

**As** a player, **I want** to choose the marker once, **so that** all my uniques look the same without a click for each.

**Rules**
- **OI-1** Above the list, "Icon for all" shows and sets the icon used by every item without one of its own.
- **OI-2** Items with their own icon keep it. "Use for all" removes those, and can be undone as in `undo-reset`.
- **OI-3** Changing the icon for all never changes an item whose icon was chosen by hand, also when both were the same picture.
- **OI-4** Settings of 1.2.4 load unchanged: the option already exists there.

**Accepted when** *given* ten items, one with its own icon, *when* the icon for all changes, *then* nine change.

**Check first.** OI-3: today an own icon that equals the shared one is not stored, so it would follow the next change.

**Built** 2026-12-23. Choices made while building it:
- An icon picked by hand is always stored, also when it is the shared one. So picking the shared picture no longer makes an item follow the others.
- For that, the picker of an item with its own icon has "Use the icon for all".
- "Use for all" shares its undo with the actions for all shown rows, and shows only while an item has its own icon. It also counts items that are not selected.
- 1.2.4 drops an own icon that equals the shared one when it loads newer settings. Nothing else differs there.

---

## Part 4: around the game file

Six more gaps, found on 2026-12-22 by asking what happens when the player picks a file, opens the app twice, or sees an error. "Run" means the app's own code was run on generated installs.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Choose a file | The game switch and the file are not compared. With the other game's file, patches are applied and backed up under the wrong game | Run for the backup, read for the check | `wrong-game` |
| An error shows | Every error ends in "Close the game and retry", also when that cannot help | Read | `right-advice` |
| Open the app twice | The window that closes last overwrites the choices of the other. Of two Applies at once, one failed on a backup file | Run | `one-window` |
| Make choices | They are saved on Apply, on a game switch and on close only. If settings cannot be written for lack of rights, the error is not caught | Read; run for the error type | `save-choices` |
| Use two installs | One path per game is remembered, so each switch needs Browse | Read | `recent-installs` |
| Free disk space | Delete backup does not say how much it frees | Read | `backup-size` |

| | Feature | Loses data today | Size |
|---|---|---|---|
| **Built** | `wrong-game` | Not any more | M |
| **Next** | `right-advice` | No | S |
| **Built** | `one-window` | Choices only, as far as known | S |
| **Next** | `save-choices` | Choices only | S |
| **Built** | `recent-installs` | No | M |
| **Later** | `backup-size` | No | S |

`wrong-game` comes first: it is the last known way to lose originals with ordinary clicks. `recent-installs` makes choosing the wrong file less likely, but does not prevent it.

### `wrong-game`: the file must belong to the chosen game

**As** a player of both games, **I want** the app to notice when the file is from the other one, **so that** I do not patch it under the wrong name.

**Today**, with one install and patches that add a digit to a file that holds `a`:

| Steps | Expected | Actual |
|---|---|---|
| Apply 1 as PoE 1, Apply 2 as PoE 2 | `a2`, or a refusal | `a12` |
| Then restore as PoE 1, then as PoE 2 | `a` | `a1`, and both backups are gone |

Restoring as PoE 2 first and PoE 1 second does return `a`, but nothing tells the player that the order matters.

**Rules**
- **WG-1** The app tells the game from the file's own content, not from its folder name. The patches already rely on one difference: PoE 2 keeps its tables under `data/balance/`.
- **WG-2** When the file is from the other game, the app offers one click: "This is a Path of Exile 2 file. Switch to PoE 2?" Switching moves the path to that game and leaves the first game's earlier path as it was.
- **WG-3** Until then, Apply is off, and the reason shows where path problems show today.
- **WG-4** Apply checks again before it writes, because the check in the window may not have finished.
- **WG-5** If the game cannot be told, the app works as today and the log says so. A future change of the game must not lock players out.
- **WG-6** Restore stays possible for a backup that was made under the wrong game, and is offered before the switch.

**Accepted when**
- *Given* PoE 1 is chosen, *when* the player picks a PoE 2 file, *then* Apply is off, nothing is written, and one click switches.
- *Given* an install patched under the wrong game by an older version, *when* it is opened, *then* it can be restored first, and holds its originals.
- *Given* a file with neither kind of table, *when* it is picked, *then* WG-5 holds.

**Check first.** Look at a real index of each game for WG-1. The difference is known here only from the paths in the code.

**Built** on 2026-12-22, and not yet tried on a real file of either game. That check matters more than usual: a wrong answer to WG-1 would turn Apply off. Choices made while building it:
- The game is told by four tables that the patches read in both games. If none is found, or both kinds are, WG-5 holds.
- Apply also stops when the install is patched under the other game: "This install is patched as PoE 1. Choose PoE 1 and click Restore original first." Restore stops only for files that were patched again under the other game, so the originals come back in the right order.
- WG-2: while the install is patched under the wrong game, the button to switch waits until it is restored.
- The window now looks into the game file each time one is chosen, not only when there is a backup.
- Backups from before the list with hashes existed are not recognized by the check for the other game.

### `right-advice`: say what helps

**As** a player who sees an error, **I want** the next step that fits it, **so that** I do not close the game in vain.

**Rules**
- **RA-1** "Close the game and retry" shows only when a file is in use.
- **RA-2** Other known causes get their own step:

| Cause | Next step |
|---|---|
| No right to write | "Windows does not let PoeRedux change this folder. Check that it is not read-only." |
| Drive full | "Free some space on drive D:, then retry." |
| A bundle or table of the game is missing or damaged | "Verify the game files in your launcher, then retry." |
| The game was patched under another path | The message as it is today, which already says what to do |

- **RA-3** For any other error the app says what failed and that the log has the details, without advice that may be wrong.
- **RA-4** The exception text goes to the log. The status bar shows it only for RA-3.

**Accepted when** each cause in RA-2, made on purpose in a test, gives its own step, and none of them mentions closing the game.

**Built** on 2026-12-23 (`ErrorAdvice`). Choices made while building it:
- Which error each fault gives was found by breaking generated installs. A drive that is full was not made: its test uses the Windows error number.
- A table that is there but cannot be read gets no advice. The likely cause is a new layout after a game update, and verifying the files would not help.
- An error in the backup's folder gets no advice about the game's folder.

**Relation.** `apply-preflight` finds some of these before a run. This covers the ones that still happen during it, and both should use the same texts. RA-1 is the same rule as OB-6 in `one-bad-patch`: whichever is built first does it.

### `one-window`: one PoeRedux at a time

**As** a player who starts the app twice, **I want** the open window, **so that** two copies do not work against each other.

**Rules**
- **OW-1** A second start brings the open window to the front and ends.
- **OW-2** This holds per Windows user, whatever folder the exe is in.
- **OW-3** If the first copy does not answer within 3 seconds, the second says so and ends. It never starts a second window.
- **OW-4** After a crash, the next start works normally.

**Accepted when**
- *Given* an open window, *when* the exe is started again, *then* no second window opens, and the first is in front, also when it was minimized.
- *Given* a run in progress, *when* the exe is started again, *then* the run goes on undisturbed.

**Relation.** `quick-apply` needs the same lock for its rule that it never runs beside the window.

**Built** on 2026-12-23 (`OneWindow`). Choices made while building it:
- The lock is the open file `running.lock` in the user's PoeRedux folder. If that folder cannot be written, the app opens without a lock.
- A second start tries the lock again until the 3 seconds are over, so starting the app while it closes opens a new window.
- If one copy runs as administrator and the other does not, the first is not asked: the second says that it does not answer.
- Version 1.2.4 and older do not know the lock, so one of them can still run beside a newer copy.

### `save-choices`: choices are kept as they are made

**As** a player who spent time on 90 mod lines, **I want** them saved at once, **so that** a crash or a power cut does not cost me the work.

**Rules**
- **SC-1** A change is saved within 2 seconds after the last one. Dragging a color does not write for every step.
- **SC-2** Nothing is written when nothing changed.
- **SC-3** A save that fails never closes the app or stops Apply. The status bar says once: "Your choices cannot be saved: {reason}".
- **SC-4** Saving on Apply, on a game switch and on close stays.
- **SC-5** If the settings could not be read at the start, nothing is saved until the player changes something, and never before a copy of the old file exists. Otherwise the defaults would replace choices that were only unreadable for a moment.

**Accepted when**
- *Given* a changed zoom, *when* the app is ended by the Task Manager 3 seconds later, *then* the next start has it.
- *Given* a settings folder without write rights, *when* the player applies and closes, *then* both work, and SC-3 showed once.
- *Given* settings that another program holds open at the start, *when* the app is opened and closed, *then* the file is unchanged.

**Relation.** With this, a wrong click is saved at once as well, so `undo-reset` is worth building first. `settings-recovery` tells the player about the case in SC-5.

### `recent-installs`: switch between installs

**As** a player with Steam and the standalone client, **I want** to pick an install from a list, **so that** I do not browse for it each time.

**Rules**
- **RI-1** For each game, the app remembers up to five files that were used for an Apply, newest first.
- **RI-2** A list beside the path offers them, with "patched" on those that have a backup.
- **RI-3** A file that is gone is shown as missing and can be taken off the list. The app does not remove it by itself: a drive can be unplugged.
- **RI-4** An install that is patched cannot be taken off the list while its game file exists.
- **RI-5** Patch settings stay per game, as decided in `backup-per-install`.

**Accepted when** two installs can be patched one after the other without Browse, and the list shows both as patched.

**Relation.** `find-game` offers installs the app has never seen; both use one list.

**Built** 2026-12-23. Choices made while building it:
- The list opens with the arrow beside "Change" in the header. It is made anew each time, so "patched" and "missing" are as they are then.
- An install with a backup is listed even if no Apply was remembered, as after an update from an older version. Installs that the launchers name come last, as "found on this PC".
- More than five stay when the older ones are patched (RI-4).
- Taking a missing install off the list keeps its backup. If the game comes back, it is listed again.
- While a backup cannot be read, no install that exists can be taken off.

### `backup-size`: show what the backup takes

**As** a player who is short of space, **I want** to see the size of the backup, **so that** I can decide if deleting it is worth it.

**Rules**
- **BZ-1** The Delete backup dialog says how much is freed: "This frees 1.2 GB on drive C:."
- **BZ-2** The button's tooltip gives the size too.
- **BZ-3** The size is that of this install's archives only, and it is read from the file system, without opening them.

**Accepted when** the number matches what the folder shrinks by, for the first and for a further install.

**Built** on 2026-12-23. The same rule in the code decides what is deleted and what is counted, so archives that were set aside as damaged and unfinished ones count too. The small list of patched files is left out of the number. When the size cannot be read, nothing is said about it.

---

## Part 5: getting the app, and understanding it

Five more gaps, found on 2026-12-22 by following a release from the tag to a player who reads the panel. "Computed" means that the default colors were compared with a published simulation of color blindness (Machado and others, 2009) and the CIE76 color difference.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Publish a release | A tag builds and publishes at once. No test runs, the version is not compared with the tag, and the changelog is text in the workflow that still describes 1.2.4. Built | Read | `safe-release` |
| Download the exe | It is not signed, the release gives no checksum, and the README does not say what Windows may show | Read | `trusted-download` |
| Read what a patch does | 10 of 18 descriptions name a game file or a file type, such as `postprocessuber.hlsl`. None says what the player may miss | Read | `plain-notes` |
| See colored mods | With one form of red-green color blindness, Annoying and Good differ by 2.3 and Great and Neutral by 3.6. With normal sight it is 75.9 and 57.2 | Computed | `clear-colors` |
| Play in another language | Mod lines and uniques are listed and searched in English only, and the name on the map is English too | Read | `own-language` |

| | Feature | Size |
|---|---|---|
| **Built** | `safe-release` | S |
| **Now** | `trusted-download` | S |
| **Next** | `plain-notes` | S |
| **Next** | `clear-colors` | M |
| **Later** | `own-language` | L |

### `safe-release`: only a tested version is published

**As** the owner, **I want** a release to stop when something is wrong, **so that** a mistake does not reach every player's game files.

**Rules**
- **RL-1** The release runs the build, the tests and `scripts/check.cs` on Windows, with the real Oodle. If one fails, nothing is published.
- **RL-2** It stops when `Version` in `PoeRedux.Shell.csproj` is not the tag.
- **RL-3** The changelog comes from a file with one section per version. Without a section for this version, it stops.
- **RL-4** The release is created as a draft. The owner reads it, starts the exe once and publishes it. The app's update check does not see drafts.
- **RL-5** The checks of RL-1 also run on every push, without publishing.

**Accepted when**
- *Given* a failing test, a wrong version or a missing changelog section, *when* a tag is pushed to a test repository, *then* no release appears, and the log names the reason.
- *Given* a correct tag, *then* a draft with the right changelog and one exe appears.

**Check first.** `init.sh` was never run in Git Bash on Windows.

**Built** on 2026-12-22. `check.yml` runs on GitHub; `release.yml` has not run yet. Choices made while building it:
- `check.yml` runs `./init.sh` on Windows for every pushed branch, and `release.yml` calls it first.
- `scripts/release.cs` compares the tag with `Version` and takes the text from `CHANGELOG.md`. It can be run by hand before a tag.
- The draft is made with GitHub's own `gh`, so no program of a third party can write to the releases.

### `trusted-download`: know that the file is the real one

**As** a player who downloads a tool that changes game files, **I want** to check it, **so that** I do not run a fake or give up at a warning.

**Rules**
- **TD-1** Each release shows the SHA-256 of its exe, computed by the release itself.
- **TD-2** The README says how to compare it, with one command for PowerShell.
- **TD-3** The README says what Windows may show for an unsigned program, and that the file should be opened only if the checksum matches.
- **TD-4** It never tells players to turn off their antivirus or Windows protection.
- **TD-5** The README and the app name one place to download from.

**Accepted when** someone who does not know the app downloads it, checks it and starts it with only the README.

**Check first.** What Windows 10 and 11 really show for the current exe. It was not seen, only expected.

**Open.** Signing would remove the cause, but a certificate costs money each year and belongs to a person or company. That is for the owner, and TD-1 to TD-5 help without it. TD-5 is decided: the README and the app point to the fork's releases.

### `plain-notes`: say what the player gets and gives up

**As** a player, **I want** each patch described by what I will see, **so that** I can choose without knowing game files.

**Rules**
- **PN-1** The panel says in one or two sentences what changes on the screen, and then what may be missed: "Hides skill and monster effects. Some boss attacks are easier to miss."
- **PN-2** File names and types move to a "Details" part that starts closed. They stay correct: experienced users and bug reports need them.
- **PN-3** A loss is named only when it was seen in the game or reported. The source is in a comment, as with the notes of today.
- **PN-4** Gains in speed are not claimed until someone measured them.
- **PN-5** `PatchNotes.cs` stays the one place for these texts, and `scripts/check.cs` fails when a patch lacks one.

**Accepted when** three players who do not know the app can say, for each patch, what they would see and what they could miss.

**Relation.** `effect-presets` shows its own warning about speed. Both texts must agree.

### `clear-colors`: colors everyone can tell apart

**As** a player who sees red and green alike, **I want** colors that I can tell apart, **so that** I do not take a bad mod for a good one.

**Rules**
- **CC-1** Color Mods offers two color sets: the one of today and "Easy to tell apart". One click sets all five group colors.
- **CC-2** In the second set, any two groups, and each group and the game's own blue, differ by at least 20, with normal sight and with each of the three simulated forms.
- **CC-3** Each of its colors has a contrast of at least 4.5 to 1 on black.
- **CC-4** When the player picks two colors that are closer than 20 with normal sight, the panel says which two. It does not forbid them.
- **CC-5** Colors that the player has set never change by themselves. Going back to them after CC-1 is one click.

**Accepted when**
- CC-2 and CC-3 are tests that compute the numbers from the set in the code.
- A color-blind player can name the group of ten lines in a screenshot from the game.

**Checked.** A search found five colors whose smallest difference is 38, so CC-2 is possible. The set still has to be chosen by eye, with Dangerous as a red.

**Built** on 2026-12-23. Choices made while building it:
- Each color of the second set is of the same kind as today: red, yellow, a pale green, cyan and a dark purple. The smallest difference is 34 with any sight, and the lowest contrast 4.7 to 1. Neutral is the darkest, because it matters least.
- CC-4 compares with the game's own blue too.
- CC-5: Custom brings the last own colors back until the app is closed, also after a Reset.
- CC-1: the sets are behind "Colors", after the groups, and a short window hides the preview. In a row of their own, with the row of `bulk-select`, they left 58 pixels for the list in the smallest window. Now it is 188.
- The standard set stays as it is, and stays the default. Nobody with color blindness has looked at the second one yet.

**Open.** Dangerous has the lowest contrast of the five today, 4.1 to 1, though it matters most. Should the default become lighter? It would change the look for everyone who never set a color.

### `own-language`: names as the player's game shows them

**As** a player of the German game, **I want** to search in German, **so that** I find the line I see on my map.

**Rules**
- **OL-1** Color Mods and Unique Items get a language choice, with the languages that the game's own files hold. It starts with English.
- **OL-2** Lists and search use the chosen language. Search also finds the English name.
- **OL-3** The name that Unique Items puts on the map is the one of the language the game runs in.
- **OL-4** Saved settings keep the keys of today, so that a change of language loses nothing.
- **OL-5** A name without a translation is shown in English.

**Accepted when**
- *Given* the German client, *when* a selected unique drops, *then* the map shows its German name.
- *Given* settings made in English, *when* the language changes, *then* the same lines and items are chosen.

**Known.** Coloring already works in every language: the patch edits all of them. Only the lists and the names on the map are English.

**Check first.** Where the games keep translated unique names. Each language has its own string tables, but the tables with item names were not looked at.

**Open.** Does anybody need it? No issue asks for it, but the screenshot in #73 is from a Russian game, and #13 is written in Russian.

---

## Part 6: the roadmap's next features in detail

No new features: these four were stories in the [roadmap](roadmap.md), too open to build or test from. Where a rule rests on something that only a real PC or game can show, it says so.

| Feature | Can be built without the game | Needs the owner for |
|---|---|---|
| `find-game` | Yes, with made-up launcher files | One look at a PC with each launcher |
| `effect-presets` | Yes | The dangers in EP-6, and the frame rate |
| `apply-preflight` | Yes, but for the open game | One try with the game running |
| `corpse-boss-revive` | Built, not seen in a game | The test below |

### `find-game`: fill in the game file

**As** a Steam user, **I want** the app to find my game, **so that** I do not need to know what `_.index.bin` is.

**Rules**
- **FG-1** The search runs when the chosen game has no path, or its file is gone. A path that works is never replaced.
- **FG-2** It reads what the launchers wrote about themselves, and never scans drives:

| Launcher | Where to look | Game file |
|---|---|---|
| Steam | Steam's folder from the registry, then every library in `steamapps/libraryfolders.vdf`, then the game's `appmanifest` file | `Bundles2/_.index.bin` |
| Epic | The launcher's manifest files under `%ProgramData%` | `Bundles2/_.index.bin` |
| Standalone | The install folder in Grinding Gear Games' registry key | `Content.ggpk` |

- **FG-3** A result counts only if the file exists. If it is from the other game, as `wrong-game` tells it, it is offered for that game instead.
- **FG-4** One result is filled in, and the status bar says: "Found your Steam install of PoE 2." Nothing is applied.
- **FG-5** Several are offered as a list with launcher and folder. None is chosen for the player.
- **FG-6** With no result, today's hint stays, and Browse opens in a likely folder if there is one.
- **FG-7** A launcher that is missing, or whose files cannot be read, is skipped without a message. The log names it.
- **FG-8** The search never holds up the window, and gives up after 5 seconds.

**Accepted when**
- *Given* a Steam library on a second drive, *when* the app starts without a path, *then* the file is filled in.
- *Given* Steam and standalone installs of one game, *when* the app starts, *then* both are listed and Apply stays off until one is chosen.
- *Given* a library list that names a drive that is unplugged, *then* the other libraries are still searched.
- *Given* a broken `libraryfolders.vdf`, *then* the app starts as today.

**Built** on 2026-12-22, tested with made-up launcher files only. How sure each place in FG-2 is:

| Place | Source |
|---|---|
| Steam's registry key, `libraryfolders.vdf`, the folder names | Upstream pull request #26 by oubahell (closed, not merged), whose author reports trying it on a PC. No code was taken from it |
| Steam's id for PoE 2, 2694490 | The game's store page |
| Steam's id for PoE 1, 238960 | SteamDB, which does not name the game clearly |
| The standalone key of PoE 2 | A post in the game's forum. PoE 1's is assumed to be alike |
| Epic's manifest folder and format | Other tools. Nobody confirmed the name that Epic gives the games |

Choices made while building it:
- A standalone install may have only `_.index.bin`, so both files are looked for. The Windows uninstall list is a second place to look.
- FG-3: the launcher says which game it is. The file itself is read only after it is filled in, and then the switch of `wrong-game` is offered.
- FG-7: a log is written once per start, and only if something could not be read or nothing was found. Otherwise the logs of Apply would be pushed out.
- FG-8: a launcher that takes too long is left out, and the results of the others count.

**Relation.** The list is the one of `recent-installs`. `starter-set` shows after this.

### `effect-presets`: choose how much to hide

**As** a player, **I want** to hide clutter but see what can kill me, **so that** I do not have to know folder names.

**Today:** the default keeps 132 folders for Effects in PoE 1 and 169 in PoE 2, chosen one by one. A danger that is not among them is hidden.

**Rules**
- **EP-1** Effects and Particles each offer Clean, Safe and Custom above the list of kept folders.
- **EP-2** Clean is today's default. Safe is Clean plus these folders. Custom is any other list.

| Folder | Effects | Particles |
|---|---|---|
| `metadata/effects/spells/monsters_effects` | Yes | Yes |
| `metadata/monsters/monstermods` | Yes | Yes |
| `metadata/particles/monster_effects` | No such files | Yes |

  Safe also turns on "Show dangerous ground" of `ground-dangers`: on a real PoE 2 install, burning, shocking and ice ground were in none of these folders. This waits for the look in the game that `ground-dangers` needs.
- **EP-3** Changing the list by hand makes it Custom. If the list then equals Clean or Safe again, that name shows again.
- **EP-4** The name of the choice is saved, not only the folders. Otherwise a later version that improves Safe would leave players on the old list and call it Custom.
- **EP-5** Settings from an older version load unchanged, and get the name that fits their list. An older version that reads new settings still gets the right folders.
- **EP-6** With Safe, these are visible in both games: elemental circles, chaos projectiles, stormcaller runes and volatiles, as named in #71.
- **EP-7** Going from Custom to Clean or Safe asks first, because the player's own list is lost, unless `undo-reset` is built.
- **EP-8** The panel says that Safe shows more and costs frames per second. It gives a number only if one was measured.
- **EP-9** Clean stays the default for everyone who already uses the patch.

**Accepted when**
- *Given* Clean, *when* Safe is clicked, *then* the row says "Safe" and Apply gives those files their originals back.
- *Given* settings from 1.2.4 with one folder added, *when* they load, *then* the choice is Custom with the same folders.
- *Given* Safe and a new version with a longer list, *when* it opens, *then* the choice is Safe with the new list.

**Found while writing this.** The two folders reported in #71 are not enough. In a run with both of them kept, Particles still emptied a file under `metadata/particles/monster_effects`, where the default itself keeps 19 folders in PoE 1 and 24 in PoE 2.

**Built** on 2026-12-23, with Clean for everyone. Not yet tried in a game. Choices made while building it:
- EP-7: there is no question. Custom brings the last own list back, also after a Reset, until the app is closed.
- Safe is saved by name and with its folders. A version that does not know the name reads the folders.
- With Safe in one patch and Clean in the other, a line says that half is still hidden, with a button for Safe in both. The player's own list in the other patch is never replaced this way.
- EP-6 is known from file names only. In the list of files that Effects changed in one PoE 2 install, 74 with "volatile" and 24 with "stormcall" in the path are in the folders of Safe. Most others are skills of players; three are in `metadata/monsters/leaguedelirium`.
- A folder can be typed with capitals or `\`.

**Open.** Should new users start on Safe? Recommended, if the owner finds it still clearly faster than no patch.

**Relation.** `folder-search` helps with Custom. Until then, a folder typed with capitals or `\` leaves Add off without a reason, as a run showed. Accept both forms as part of this feature: it is one line.

### `apply-preflight`: check before writing

**As** a player, **I want** to know what is in the way before anything changes, **so that** I can fix it and go on.

**Rules**
- **AP-1** Before Apply and Restore, these are checked in this order. The first that fails stops the run:

| Check | How | Message |
|---|---|---|
| No file is read-only | See `read-only-file-guard` | "_.index.bin is read-only. Clear that in its properties, then apply again." |
| The game is closed | The game file can be opened for writing | "Close Path of Exile 2, then apply again." |
| The folder can be written | A small file is made in the bundle folder and deleted | "Windows does not let PoeRedux change this folder. Check that it is not read-only." |
| The bundles are there | Those that the patches read exist | "Verify the game files in your launcher, then apply again." |
| There is room | See AP-3 | "Drive D: needs 1.4 GB more. Free some space, then apply again." |

- **AP-2** The file decides whether the game is open, not a list of program names. A name may only improve the message: if another program holds the file, it says "Another program is using the game files."
- **AP-3** Room is checked once the run knows what it will write, and before it writes: the new files on the game's drive, and the new originals on the backup's drive. If both are on one drive, the two are added up.
- **AP-4** The need is counted before compression, so it is never too low. The message says "up to" when that matters.
- **AP-5** For Restore, the messages end in "then restore again."
- **AP-6** A check that cannot be made, such as free space on a network drive, does not stop the run. The log says so.
- **AP-7** A failed check changes no game file and no backup, and leaves no test file behind.
- **AP-8** The checks before reading take less than half a second.

**Accepted when**
- Each row of AP-1, made on purpose in a test, gives its message, and a comparison of all files shows no change.
- *Given* the running game on Windows, *when* the player applies, *then* the first message shows, for `_.index.bin` and `Content.ggpk`.
- *Given* room for the game's part but not for the backup's on the same drive, *then* the run stops.

**Relation.** The texts are those of `right-advice`, which covers what still fails during the run.

### `read-only-file-guard`: name a read-only game file, and offer to change it

**As** a player whose game file has the Windows Read-only attribute, **I want** PoeRedux to say which file it is and to clear it, **so that** Apply does not fail with "access denied".

**Rules**
- **RO-1** Before Apply and Restore open the game file, the attribute is checked on it and on PoeRedux's own `Folders/PoeRedux_N.bundle.bin`, which a run replaces. The game's bundles are only read, so theirs does not matter.
- **RO-2** If one is read-only, the run stops before it touches the game or the backup, names the file, and offers "Clear read-only and retry". That removes the attribute from the files it named, and nothing else, and then runs the same Apply, Restore or round of a search again.

**Accepted when** *given* a read-only `_.index.bin` or `Content.ggpk`, *when* the player applies, *then* the message names it, no file of the game or the backup has changed, and one click finishes the Apply.

**Relation.** The first check of `apply-preflight`. Remove PoeRedux names the file too, without the button.

### `corpse-boss-revive`: keep revived bosses visible

**As** a player, **I want** to see the boss I am fighting, **so that** I do not die to nothing.

**What is known.** #74 reports that Kulemak is invisible in his second phase. The reporter suspects Corpses and did not test it.

**What the code says.** Corpses stops drawing a monster a second after it dies, and also one that appears already dead. It is drawn again only when its "Revive" action starts. A boss that returns in another way would stay invisible. That fits the report.

**What the game files say,** read on 2026-12-23. Kulemak has no "Revive" action. He returns with "Emerge2" and "Emerge3", whose animations are `revive_01` and `epic_revive_01`, so Corpses never drew him again. The lightning golem boss of Incursion in PoE 1 returns with "Emerge", also without "Revive". Both games have an event for every return, `on_revive`, and PoE 1 draws some of its own monsters again in it. No monster hides itself there.

**Built** on 2026-12-23, before the test, because the files showed the cause: `on_revive` draws the monster, and Corpses does so once more a second later, when the delay of a death just before the return has run out. The test now checks the fix.

**Test for the owner,** in PoE 2 at Kulemak, with a version that has the fix. Apply before each fight, and note whether he is visible in every phase:

| Fight | Patches on | If he is invisible |
|---|---|---|
| 1 | Only Corpses | The fix is not enough: use CB-3 |
| 2 | Only Effects and Particles | They are the cause: his folder is missing from the kept ones, and this moves to `effect-presets` |
| 3 | None | The game itself does it: close this feature |

Fights 2 and 3 are needed only if he is visible in fight 1. A recording of the moment he returns helps to find the action the game uses.

**Rules**
- **CB-1** A monster that can fight is always drawn, however it came back.
- **CB-2** Ordinary bodies still vanish a second after death, and bodies that were there from the start stay hidden.
- **CB-3** If the game file has no sure sign of a monster's return, bosses are left out of the patch as a whole. A visible body is better than an invisible boss.
- **CB-4** Black Screen hides bodies with the same code, and gets the same fix.

**Accepted when** Kulemak is visible in every phase with Corpses on, and at least two other bosses that die and return, one in each game, are too.

---

## Part 7: what players asked for

Five features from the upstream issues. All 77 issues and pull requests were read again on 2026-12-22, this time for requests that no feature here covers. Most were written for older versions, and most have no votes, so they show that a wish exists and not how many share it.

| Request | What happens today | Issues | Feature |
|---|---|---|---|
| "DLL not found" on a fresh Windows | `oo2core.dll`, which the app brings along, needs `VCRUNTIME140.dll`. Windows does not always have it, and the app did not check. Built | #19, #34, #38 | `start-check` |
| Hide one annoying skill, not all | Effects and Particles hide everything except a list. To hide one skill, all others would have to be on that list | #5, #21, #36, #44, #45 | `hide-only` |
| Most of the ground is missing at a high zoom | Camera offers up to 10 and does not say where the picture breaks. The screenshot is from PoE 2; its zoom is not given | #73 | `zoom-limit` |
| "It's easy to lose track of" the own marker on the minimap | Minimap changes walls and floor, but not the marker | #58 | `player-marker` |
| Must I restore before a game update? Will it work in the new league? | The README does not answer | #30, #49, #72 | `player-questions` |

| | Feature | Size |
|---|---|---|
| **Built** | `start-check` | S |
| **Built** | `hide-only` | M |
| **Next** | `zoom-limit` | S |
| **Next** | `player-questions` | S |
| **Later** | `player-marker` | not known |

### `start-check`: say what Windows is missing

**As** a player with a new PC, **I want** the app to run or to say what it needs, **so that** I do not download DLL files from unknown sites. In #19 and #34 players did just that.

**Rules**
- **ST-1** The release does not bring `VCRUNTIME140.dll` along. Microsoft lets only licensed Visual Studio users distribute it, and the owner decided on 2026-12-22 to keep to the message and the button.
- **ST-2** At the start, before a game file is opened, the app loads `oo2core.dll` once.
- **ST-3** If that fails, the window says: "The Visual C++ runtime that PoeRedux needs is missing." A button opens Microsoft's own download page.
- **ST-4** Apply and Restore are off until it works. "Try again" checks without a restart, if Windows allows that.
- **ST-5** The app never downloads or installs it by itself, and never points to another site.
- **ST-6** The log has the full error.

**Accepted when** *given* a clean Windows without the runtime, *when* the released exe starts, *then* it works, or ST-3 shows.

**Known.** The import was read from the DLL in this repository. The error itself was not reproduced: it needs a clean Windows, such as Windows Sandbox.

**Built** on 2026-12-22, and not yet tried on Windows. Choices made while building it:
- The check loads Oodle the way the bundle library does, and only on Windows: there is no Oodle for other systems.
- If the runtime is there and `oo2core.dll` still cannot be loaded, the app says to download PoeRedux again.
- After a "Try again" that did not help, the text changes to "still missing", so that the button does not seem dead.

### `hide-only`: hide only the chosen effects

**As** a player whose eyes hurt from one skill, **I want** to hide that one, **so that** I still see everything else.

**Rules**
- **HO-1** Effects and Particles each get a second way to choose: "Hide everything except" as today, or "Hide only these".
- **HO-2** Each way has its own list. Switching between them loses neither.
- **HO-3** Folders match as they do today, by the start of their path. Shop effects stay with their own patch.
- **HO-4** An empty "Hide only these" list is `nothing-chosen`: the row says so, and nothing is hidden.
- **HO-5** Settings of older versions load as "Hide everything except", unchanged.
- **HO-6** A ready-made entry, such as Shock Nova or the Wretched Defiler, is offered only after someone saw in the game that it hides the right effect and nothing else. A comment says who, when and in which game.

**Accepted when**
- *Given* one folder in "Hide only these", *when* applied, *then* only files under it change.
- *Given* a change from one way to the other, *when* applied, *then* files that are no longer hidden hold their originals.

**Relation.** Build it after `effect-presets`, whose choices are in the same place: "Hide only these" becomes one more choice there and not a second switch. Without `folder-search` only people who know the folders can use it.

**Limit.** #2 and #8 say that some skills stay visible even with everything hidden. This does not change that.

**Built** 2026-12-23, without the ready-made entries of HO-6: those wait for a look in the game. Choices made while building it:
- It is a fourth choice, "Hide only", beside Clean, Safe and Custom. The kept folders are saved while it is in use, and the hidden ones while it is not. The list that waits does not make a patch "not applied yet".
- The other patch is never switched by itself. While the two are in different ways, "Also in Particles" is gone, because a folder to hide would land among those Particles keeps. A line says what the other patch still does, with a button that hides the same folders there.
- An older version that reads these settings ignores the hidden folders and hides everything except the kept ones.
- When a hidden folder is no longer in the game, Apply says that its effects may show again.

### `zoom-limit`: say where the picture breaks

**As** a player, **I want** to know how far I can zoom out, **so that** I do not walk over ground that is not there.

**Rules**
- **ZL-1** For each game, the highest zoom at which the ground is complete is measured in the game, and the number is in the code with date and place.
- **ZL-2** Above it, the panel says: "At this zoom, parts of the ground may be missing."
- **ZL-3** The player can still choose it. The range up to 10 stays.
- **ZL-4** All one-click presets are at or below it.
- **ZL-5** A zoom that is already saved is never changed.

**Accepted when** the ground is complete at the limit in a town, an open area and a map, at 16:9 and 21:9, in each game.

**Check first.** Whether zoom alone causes it. The screenshot may show other patches too. If the game has a setting for how far it draws, a fix is better than a warning.

### `player-questions`: answers in one place

**As** a player, **I want** the common questions answered, **so that** I do not have to open an issue and wait.

**Rules**
- **PQ-1** The README gets a section "Questions", and the app links to it.
- **PQ-2** It answers at least: Do I restore before a game update? What do I do after one? Will it work in a new league? A patch found nothing, what now? The game does not start, what now?
- **PQ-3** Each answer was checked against what the app does, and is at most three sentences.
- **PQ-4** On the question of bans (#49), it says only what is known: the app changes game files, and whether that is allowed is decided by the game's terms. It gives no promise.

**Accepted when** the questions of #30, #49 and #72 can be answered with a link.

**Relation.** `leave-clean` adds "Removing PoeRedux" to the README. Both fit in one change. For PQ-4 see the roadmap's second decision.

**Built** on 2026-12-23. "Questions and answers" is in the menu that `leave-clean` made. It opens the README of the repository that the releases come from, so the section is there once this version is merged into it. `scripts/check.cs` fails when the heading is gone.

### `player-marker`: find yourself on the minimap

**As** a player in a crowded fight, **I want** a marker I can see, **so that** I know where I am.

**Rules**
- **PM-1** Minimap gets a color and a size for the player's own marker. Other shapes come only if the game's icons allow it.
- **PM-2** The defaults look like the game's own.
- **PM-3** Party members keep their markers, so that nobody mistakes one for the other.

**Accepted when** the marker is easy to find in a screenshot with 20 monster icons, in both games, and party members look as before.

**Check first.** Which file draws the marker. This is not known. If the game draws it from the program itself and not from a file, close this feature.

### Asked for, but not planned

| Request | Why |
|---|---|
| A route for PoE 2 quests (#58) | The upstream author said no. It also needs the player's position, like #62 in the roadmap |
| Shrink `Content.ggpk` (#34) | It rewrites the game's largest file for one request. An error there costs a full download |

---

## Part 8: seeing it, reaching it, and doing it once

Four more gaps, checked on 2026-12-23. "Run" means that the real code or window was run on macOS. No issue asks for these, so how many players they affect is unknown.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Open the app on a small screen | The window is never smaller than 1000x640. A 1366x768 screen at 125% has about 1093x614, less the taskbar, so the bar with Apply may be off the screen. Built | Read; with the limit removed, the window was drawn at 1092x566 and everything could be reached | `small-screens` |
| Choose a patch | Color Mods and Minimap have a preview. The others are described in words only, and the README has one picture, of the window | Read | `patch-pictures` |
| Play both games | Every option is set twice. 17 of the 18 patches are in both games, 11 of them with options | Run | `copy-to-other-game` |
| Use a keyboard or a screen reader | Apply has Ctrl+Enter and focus is visible. But the path field and the three window buttons have no name, and nothing announces the result | Run for the names, read for the rest | `spoken-status` |

| | Feature | Size |
|---|---|---|
| **Built** | `small-screens` | S |
| **Next** | `patch-pictures` | M |
| **Built** | `copy-to-other-game` | M |
| **Later** | `spoken-status` | S |

**Checked, and no gap.** Changed lists of kept folders do get new default folders after an update: only the differences from the defaults are saved.

### `small-screens`: the whole window fits

**As** a player with a small laptop, **I want** to see the whole window, **so that** I can reach Apply.

**Rules**
- **SC-1** The window can be made as small as 1000x540.
- **SC-2** It never opens larger than the free part of the screen, without the taskbar.
- **SC-3** The status bar with Apply is always visible. The tiles and the panel scroll.
- **SC-4** The app remembers the size, and whether it was maximized. If the saved size no longer fits, SC-2 applies.

**Accepted when** *given* 1366x768 at 125% on Windows, *when* the app opens, *then* the title bar and Apply are both visible, also with the list of found installs open.

**Check first.** What Windows does today in this case. It was calculated, not seen.

**Limit.** At 150% that screen is only about 911 wide. This would need another layout, and is not part of this.

**Built** on 2026-12-23, and not yet seen on a small Windows screen. Choices made while building it:
- On a screen with less than 1000x540 free, the window gets as small as the free part, although the layout is not made for it.
- A size is saved only after the user changed it. A window that was made to fit a small screen opens at full size on a larger one.
- The list of found installs scrolls after four lines, so that it cannot push the status bar out.

### `patch-pictures`: see what a patch does

**As** a new player, **I want** to see the game before and after, **so that** I can choose without trying 18 patches one by one.

**Rules**
- **PP-1** The panel of a patch shows two small pictures of the same place: without and with the patch.
- **PP-2** The first are the patches where words help least: Light, Environment, Screen Filters, Delirium, Effects and Particles.
- **PP-3** Each picture is taken with only that patch on, at its defaults, and names the game and the date.
- **PP-4** The pictures come with the app. Nothing is downloaded.
- **PP-5** A patch without pictures looks as it does today.
- **PP-6** All pictures together add at most 3 MB to the exe, which has 23 MB today.

**Accepted when** someone who does not know the app can say, from the pictures alone, what each patch of PP-2 does.

**Needs the owner.** Only someone with the game can take the pictures. They should show no names of other players and no chat.

**Relation.** `plain-notes` improves the words in the same place. The pictures can also go into the README.

### `copy-to-other-game`: set it up once

**As** a player of both games, **I want** to take my choices along, **so that** I do not set everything twice.

**Rules**
- **CG-1** One action: "Copy my choices to PoE 2", or to PoE 1.
- **CG-2** It takes along which patches are on, and the options that mean the same in both games: Camera, Minimap, and the switches of Environment, Light and Screen Filters.
- **CG-3** It leaves out what belongs to one game: the game path, unique items, mod lines, icons, and lists of kept folders. The app says so before it copies.
- **CG-4** It asks first, because it replaces choices, and one click brings the old ones back.
- **CG-5** Patches that the other game does not have are left out.
- **CG-6** It changes settings only. No game file is touched before Apply.

**Accepted when** *given* a zoom of 3.1 and an own list of kept folders in PoE 1, *when* copied, *then* PoE 2 has the zoom, and its own list of kept folders is unchanged.

**Why CG-3.** Loading accepts everything: a unique item that was saved for PoE 1 was also accepted for PoE 2. The app has to choose what fits.

**Relation.** `profiles` would cover part of this. If it is built first, build this on top of it. CG-4 can use `undo-reset`.

**Built** 2026-12-23. Choices made while building it:
- The action is in the menu beside Minimize. "Undo copy" is in the status bar right after it, and in the menu until PoeRedux closes, because a player switches games to see the result.
- Options at their defaults are copied too: they replace what the other game had.
- A patch that only the other game has, such as Atlas Fog, stays on or off as it was there.
- Undo brings back only what the copy replaced. Other choices made since then stay.
- While `find-bad-patch` runs in either game, nothing is copied: it goes by the patches that were on.
- A test fails when a patch with options is neither copied nor left out on purpose.

### `spoken-status`: names and results for screen readers

**As** a player who uses a screen reader or only a keyboard, **I want** to hear what a control is and how Apply ended, **so that** I can use the app without seeing the status bar.

**Rules**
- **SP-1** The path field and the minimize, maximize and close buttons have names.
- **SP-2** The result of Apply and Restore is announced when it appears. The stages in between are not: there are too many.
- **SP-3** The state that the dot shows by color is also in the announced text: "Warning" or "Error" comes first.
- **SP-4** F6 moves between the patches, the panel and the status bar. Today the window has 57 places where Tab stops.
- **SP-5** A test fails when a control that can have focus has no name.

**Accepted when** Narrator on Windows reads the name of every control in the window, and the result of an Apply on a copy.

**Built** on 2026-12-23. Choices made while building it:
- A text block is always called by its text, whatever name it is given. So the status text is hidden from screen readers, and an invisible line next to it holds only the result. During a run it says "Working" once.
- The same result twice is announced twice.
- F6 also goes to the bar of `find-bad-patch` while that is open, and passes over a part where nothing can have the focus. Each part remembers where the focus was. Shift+F6 goes back.
- "All on" also names its column, because there are three.
- SP-5 runs the real window without a screen (`Avalonia.Headless`), for both games, with every panel, what opens from it, and the dialogs.

---

## Part 9: after an update, and when something goes wrong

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

### `problem-report`: one click for a useful report

From the [roadmap](roadmap.md), where #50, #61, #69 and #70 are the reason.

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

From the [roadmap](roadmap.md), where #40, #45 and #75 are the reason.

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

From the [roadmap](roadmap.md), where the steps are described. #48, #59 and #68 are the reason.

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

---

## Part 10: originals that can be trusted

Two gaps, found on 2026-12-23 by running Apply and Restore on generated installs. In both, Restore reports success while the game is not in its original state. No issue reports them, and a player could hardly tell: the app says that all is well.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Restore, after a byte in the backup archive changed, as on a failing disk | The wrong bytes are written into the game, "Restored 3 files" is shown, and the backup is deleted. The hash of the original is in the backup list, but is not compared. Built | Run | `checked-originals` |
| Apply, after Windows was installed again with the game on another drive, or from a second Windows account | The app shows no backup and takes patched files for originals: `a1` becomes `a11`. Restore then returns `a1` and reports success. Built | Run, with another backup folder | `patched-elsewhere` |

| | Feature | Size |
|---|---|---|
| **Built** | `checked-originals` | S |
| **Built** | `patched-elsewhere` | M |

**Checked, and no new gap.** When one of several archives is deleted, `lost-backup-guard` keeps its files listed.

### `checked-originals`: never write a damaged original

**As** a player, **I want** Restore to put back exactly what was there, **so that** "Restored" is true.

**Rules**
- **CO-1** Before an original from the backup is used, by Apply or by Restore, its hash is compared with the one in the backup list.
- **CO-2** Apply stops before it writes anything: "3 originals in the backup are damaged. Click Restore original, then verify the game files in your launcher."
- **CO-3** Restore puts back every good original and leaves the others as they are. The result is a warning with their number, and says to verify the game files.
- **CO-4** Files that were not restored stay listed as patched without a backup, as in `lost-backup-guard`, so that the next Apply cannot take them for originals.
- **CO-5** An archive with a damaged original is not deleted. It is kept, renamed, for a bug report.
- **CO-6** A new original is read back from the archive and compared before the game file is changed. If it differs, nothing is written.
- **CO-7** An entry without a hash, from an old version, is used as today, and the log says so.

**Accepted when**
- *Given* three patched files and one damaged original, *when* the user restores, *then* two hold their originals, the third is unchanged, and the result is a warning.
- *Given* the same backup, *when* the user applies, *then* no game file changes.
- *Given* an archive that cannot be opened at all, *then* CO-3 and CO-5 hold for all its files.

**Measured** on 2026-12-23, on a Mac, with 50,000 made-up originals of 476 MB: CO-6 adds 0.7 s to the first Apply, and CO-1 adds 0.2 s to reading all of them.

**Relation.** `backup-repair` is about a damaged list, this about damaged originals. Its third example is covered here.

**Built** on 2026-12-23, and tested on generated installs only. Choices made while building it:
- An archive that another program holds open is not damaged: the run stops with an error, and nothing is lost.
- The archive is kept as `.zip.broken` until the next Restore without damage, or until the user deletes the backup.
- Added objects stay in the game while a damaged file may use them.
- CO-6 reads the archive back through Windows, which may answer from memory. It finds a wrong archive, but not every fault of a drive.
- An original is checked when it is needed. Damage to one that is not in use is found later.

### `patched-elsewhere`: notice patches without their backup

**As** a player with a new Windows, or who shares the PC, **I want** to be told that the game is already patched, **so that** I do not lose the way back.

**Rules**
- **PE-1** Apply adds a small file under `metadata/poeredux/` to the game's index: the mark that this install is patched, with the number of its backup. Restore changes it to "restored", because restored originals stay in PoeRedux's bundles and would look patched without it.
- **PE-2** The mark has no name of a person, account or PC.
- **PE-3** If the mark says "patched" and this account has no backup with that number, Apply is off and nothing is written.
- **PE-4** The message is: "This game is patched, but its backup is not in this Windows account. Restore it from the account that patched it, or verify the game files in your launcher."
- **PE-5** A game whose index was replaced by an update or by verifying has no mark and no files in PoeRedux's bundles. It counts as clean.
- **PE-6** An install without a mark and without a backup, but with files in PoeRedux's bundles, was patched or restored by an older version. The app cannot tell which, so it asks before the first Apply: "This game may still be patched. If you are not sure, verify the game files first." The default answer is to cancel.
- **PE-7** The mark is written and changed in the same save of the index as the patches, so that a crash never separates them.

**Accepted when**
- *Given* a patched game and an empty backup folder, *when* the app opens, *then* PE-4 shows, and Apply changes no file.
- *Given* the same game after verifying, *then* Apply works and backs up clean originals.
- *Given* the first account again, *when* the user restores, *then* every original is back, and the second account can apply.
- *Given* a restored game without a mark, *when* the user confirms PE-6, *then* Apply works.
- All of these with `_.index.bin` and with `Content.ggpk`.

**Check first.** Whether the game accepts such an extra file. Unique Items already adds objects in the same place, but `PatchPlan.IsObjectPath` has to allow the name.

**Built** on 2026-12-23, and tested on generated installs only. Choices made while building it:
- The mark is `metadata/poeredux/install.ot` (`InstallMark`). The backup list names it as an added file, so that version 1.2.4 removes it when it restores. That was tried with the code of 1.2.4.
- Restore is off as well when PE-3 holds. An old backup of this account could fit by chance: patches that empty a file write the same bytes whatever the game version.
- If the game changes while PE-3 holds, the window looks again when it comes to the front, so no restart is needed.
- PE-6 also asks for bundles from before 1.2.3, whose names other tools use too. Their users may be asked once.
- An install that this account patched before gets its mark with the next Apply. Until then, another account is asked as in PE-6.
- An unpatched game gets no mark when an Apply changes nothing.
- The status bar shows two lines, because PE-4 was cut off.

**Limit.** A version without this feature does not know the mark. If it patches a restored game, the mark still says "restored", and another account is not warned.

**Relation.** This also closes the fault that `lost-backup-guard` leaves open: a backup folder that was deleted by hand.

**Open.** Should the backup be in the game folder instead? Every account would find it, and it would survive a new Windows. But it takes space on the game's drive, and a launcher or an uninstall may delete it. Not recommended without a test of each launcher.

---

## Part 11: the routine after each update

Two more gaps, and rules for two features of the roadmap, written on 2026-12-23. "Run" means the app's own code was run on a generated install.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| The player verified the game files on purpose, to get rid of the patches | Each start says "1 patched file was replaced, probably by a game update. Apply again." Only Restore original ends that, and nothing says so | Run | `undone-on-purpose` |
| Apply or Restore is off | With no patch on, the app has no text for why Apply is off. For a missing or wrong file it has one, as the button's tooltip, but a button that is off shows no tooltip | Run for the text and the default of Avalonia; not seen on Windows | `why-off` |

| | Feature | Size |
|---|---|---|
| **Next** | `why-off` | S |
| **Next** | `undone-on-purpose` | S |
| **Later** | `quick-apply` | M |
| **Later** | `profiles` | M |

### `why-off`: a button that is off says why

**As** a player, **I want** to know what is missing, **so that** I do not click a gray button and give up.

**Rules**
- **WO-1** Apply, Restore original and Delete backup show their tooltip also while they are off.
- **WO-2** While a button is off, the tooltip gives the first reason that holds:

| Button | Reasons, in this order |
|---|---|
| Apply | The app is working. What is wrong with the game file, with the texts of today. "Turn on at least one patch. To take patches out, click Restore original." |
| Restore original | The app is working. What is wrong with the game file. "There is nothing to restore." |
| Delete backup | The app is working. "There is no backup for this game file." |

- **WO-3** The second sentence for Apply shows only if there is something to restore.
- **WO-4** Without a game file, the status bar says "Choose the game file" and not "Game files untouched": the app has not looked at any.
- **WO-5** A screen reader reads the reason with the button.

**Accepted when**
- *Given* a patched game and all patches off, *when* the mouse is over Apply, *then* the player reads how to take the patches out.
- *Given* no game file, *when* the app opens, *then* the status bar does not say that game files are untouched.

**Relation.** `spoken-status` covers the other names for screen readers. If the wrong game is chosen, the status bar already says so.

### `undone-on-purpose`: verifying the files is a way out

**As** a player who verified the game files to be rid of the patches, **I want** the app to accept that, **so that** it does not ask me to apply at every start.

**Rules**
- **UP-1** When files were replaced, the notice has two buttons: "Apply again" and "Leave it".
- **UP-2** "Leave it" does what Restore original does: files that are still patched get their originals back, and the backup goes.
- **UP-3** If some files are still patched, "Leave it" first says how many it will restore. If none is, it asks nothing.
- **UP-4** The result says "The patches are out of the game", and not "Restored 0 files, 1 skipped (updated by the game)".
- **UP-5** The choices of patches and options stay, so that Apply works later.
- **UP-6** Without a click, everything stays as today: the notice returns at the next start.
- **UP-7** "Apply again" is the Apply button and follows the same rules, also when it is off.

**Accepted when**
- *Given* a patched game whose files were all verified, *when* "Leave it" is clicked, *then* the notice is gone, also after a restart, and no file of the game changed.
- *Given* a game update that replaced half of the patched files, *when* "Leave it" is clicked, *then* the other half holds its originals, and the updated files are as the update made them.

**Built** on 2026-12-23. The result of UP-4 also shows after Restore original, when nothing had to be put back or the game replaced files.

**Relation.** Restore already does the work for UP-2. `reapply-notice` made the notice.

### `quick-apply`: apply again with one click

From the [roadmap](roadmap.md), where #55 is the reason.

**As** a player, **I want** a shortcut that applies my saved choices, **so that** the routine after an update is one click.

**Rules**
- **QA-1** `PoeRedux.exe --apply poe1` or `poe2` applies the saved patches of that game to its saved game file. Any other argument shows how to use it and changes nothing.
- **QA-2** It makes every check that the window makes before an Apply: the runtime, the game file, the right game, lost backups. If one fails, nothing is written.
- **QA-3** A small window shows the stage and then the result. A success closes after 5 seconds. A warning or an error stays until it is closed.
- **QA-4** The exit code is 0 for a success or a warning, and 1 if nothing was applied.
- **QA-5** If PoeRedux is already open, the shortcut brings that window to the front and applies nothing: it may hold choices that are not saved yet.
- **QA-6** It never asks a question. Where the window would ask, it stops and says to open PoeRedux.
- **QA-7** "Create a shortcut" in the app puts one on the desktop for the chosen game. It names the game: "Apply PoE 2 patches". If the exe was moved since, Windows says that the target is gone.
- **QA-8** The small window cannot be closed while it writes, as the main window today.
- **QA-9** It never runs by itself: not at the start of Windows, and not after an update.

**Accepted when**
- *Given* saved patches and a game that was updated, *when* the shortcut is clicked, *then* the game holds the same bytes as after Apply in the window.
- *Given* the file of the other game, a missing file or no patch chosen, *when* it is run, *then* nothing changed, the reason shows, and the exit code is 1.

**Depends on** `one-window` for QA-5. `apply-preflight` makes QA-2 more useful: the game is often still open.

### `profiles`: save, switch and share settings

From the [roadmap](roadmap.md), where #23 and #43 are the reason. The evidence is thin.

**As** a player, **I want** one set of patches for mapping and one for bosses, and to give mine to a friend, **so that** nobody sets everything twice.

**Rules**
- **PF-1** A profile is a name, the patches that are on, and their options, for one game. It never has a path, a user name or anything about the backup.
- **PF-2** Switching to a profile changes the choices in the window only. The game changes with the next Apply, and the status bar says so.
- **PF-3** If the choices in the window are not saved in a profile, switching keeps them as "Before the switch", which the next switch replaces.
- **PF-4** Export writes one file. Import reads it as a new profile, and never replaces one with the same name: it becomes "Bosses (2)".
- **PF-5** Before an import is kept, the app shows what is in it: the game, the patches, and how many options differ from the defaults.
- **PF-6** Unknown patches and invalid values are left out and named. A profile of the other game is refused with one sentence.
- **PF-7** A file over 1 MB, or one that is not a profile, is refused without an error text of the program.
- **PF-8** An import never turns on an experimental patch without saying so in PF-5.
- **PF-9** Without a profile, the app looks and works as today. An older version still finds the choices that were used last.

**Accepted when**
- *Given* a profile that was exported and imported on another PC, *then* an Apply there on the same game version gives the same bytes.
- *Given* a file that was changed by hand to hold a path, *when* it is imported, *then* the path of the game file stays as it was.

**Relation.** `copy-to-other-game` copies between the games, which a profile does not. `save-choices` decides when choices are saved, so build it first.

## Part 12: when writing the game stops half way

Two features about one moment: the PC loses power, or Windows stops, while the game's index is written. The crash tests stop between the steps of a run, never inside this one. Written on 2026-12-23. "Run" means the app's own code was run on a generated install, with an index that is half new and half old.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| The index was written half way, and still opens | The window says "1,500 files patched, backed up", as always. Restore then says "Restored 194 files, 1,306 skipped (updated by the game)" and deletes the backup. 1,306 files stay wrong and their originals are gone. Built | Run | `unknown-bytes` |
| The same, and the index does not open | Restore stops with an error and the backup stays. Only verifying the game files helps | Run | `whole-index` |
| `_.index.bin` is saved | The new index is written over the old one, in the same file. In `Content.ggpk` its record stays in the same place too | Run | `whole-index` |
| The game's drive is full while the bundles are written | Apply stops with an error, and the game still has its old files. Restore, and Apply with space again, both work | Run, with a small drive | None needed |

**How likely is it?** Not known, but less likely than it looked. The first row was found with a stand-in for Oodle. On Windows, with the real one, an index file cut in the same place did not open, which is the safer case: the run stops and the backup stays. One cut between two compressed blocks may still open.

| | Feature | Size |
|---|---|---|
| **Built** | `unknown-bytes` | S |
| **Later** | `whole-index` | M |

### `unknown-bytes`: keep the backup when something does not add up

**As** a player whose PC stopped during an Apply, **I want** the app to keep my originals until the game is right again, **so that** Restore does not throw them away.

A file with bytes that PoeRedux did not write counts as replaced by the game today. But the game never writes to PoeRedux's bundles. If such a file is in one of them, something is damaged.

**Rules**
- **UB-1** A file in the backup list that the index places in a `Folders/PoeRedux_N` bundle, with bytes that are neither its original nor a known write, is "unknown". It does not count as replaced by the game.
- **UB-2** Apply stops before it writes anything: "The game's files are damaged. Verify the game files in your launcher, then apply again."
- **UB-3** Restore puts back the original of each unknown file too. The original is checked first, as in `checked-originals`.
- **UB-4** If a run finds an unknown file, it does not delete the backup, even if every file was put back. The result is a warning: "Restored 1,500 files. The game's files were damaged: verify them in your launcher. The backup is kept."
- **UB-5** Once the game files are verified, the next look at the game forgets these files, as it does today for files the game replaced.
- **UB-6** The check at the start does not say "probably by a game update" about unknown files. It reads only the index, so it cannot count them.
- **UB-7** The log has the number of unknown files and the first ten paths.

**Accepted when**
- *Given* the first row of the table above, *when* the player restores, *then* the backup is still there and the result is a warning.
- *Given* the same install, *when* the player applies, *then* no game file and no backup changes.
- *Given* a real game update, *then* everything works as today.

**Checked** by reading the code. An honest install can have unknown files when its backup list was put back from an older copy, or when an older version patched a second install. The way on is to verify the files, or to click Restore original: Apply works again after both.

**Relation.** `backup-repair` is about a damaged list, `checked-originals` about damaged originals, and this about a damaged game.

**Built** on 2026-12-23, and tested on generated installs only. Choices made while building it:
- If a run finds an unknown file, files that seem replaced by the game keep their originals too: in a damaged index that may not be true.
- The kept backup is deleted when the app next opens and the game loads none of its files from PoeRedux's bundles, or by the next Restore that finds nothing wrong.
- Damage outside PoeRedux's bundles is not found. There, other bytes look like a game update.

### `whole-index`: the old index or the new one, never half

**As** a player, **I want** a power cut to leave a game that works, **so that** I do not have to download files again.

**Rules**
- **WI-1** For `_.index.bin`, the new index is written to a new file next to it and flushed to the drive. Then it takes the place of the old one in one step.
- **WI-2** The new bundles are flushed to the drive before that step. The old ones are deleted only after it.
- **WI-3** `Content.ggpk` is too big to copy. New bundles go only where the game has nothing yet: free records and past the end. Every other change waits. Before the first of them is written, a journal of all is saved in the backup folder with the install's path and a hash, and flushed. It is deleted when the run has finished.
- **WI-4** If the app finds a whole journal at the start, the last run did not finish. Apply and Restore are off, and the notice has one button: "The last run did not finish. Repair the game."
- **WI-5** Repair writes what the journal holds, so the last run is finished, then checks that every file in the backup list can be read. If that fails, the text says to verify the game files. The backup stays in both cases.
- **WI-6** Repair does nothing if the game was updated or verified since. The app then deletes the journal and says nothing. It knows by the sectors: each must hold its old bytes or its new ones.
- **WI-7** A file left over from an unfinished run is deleted by the next run that finishes.
- **WI-8** If the new index cannot take the old one's place, because another program holds it, nothing has changed and the run says so.

**Accepted when**
- *Given* a run stopped at any byte of the index, *when* the game is opened, *then* every file has its old bytes or every file has its new ones. For `Content.ggpk`, this holds after Repair.
- *Given* a stopped run, *when* the player restores, *then* all files hold their originals.

**Tried.** With the old index and its bundles put back, Restore gave all 3,000 files their originals. That was `_.index.bin` only.

**Checked** on 2026-12-23, in the source of LibGGPK3 2.7.5.
- The index can be written to another file: LibBundle3 writes all of it anew and flushes once at the end. The swap happens in that flush.
- In `Content.ggpk` the old index alone is not enough. A run also moves the record of the index, and changes folder records, the list of free records and the header. So WI-3 to WI-6 use a journal, not a saved index.

**Built** on 2026-12-23. Tests stop the commit before each write, and mix old and new sectors at random. On a generated game with 84,000 files it took no longer than before.

**Relation.** `unknown-bytes` is still needed: it also covers damage that has another cause. `apply-preflight` stops a run on a full drive before it starts, and must count the room for the second index.

## Part 13: a kept effect that is still hidden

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

**Recommendation.** Do not build it for every kept folder. First add the particle folders of bosses to the built-in list of Particles, as part of the check in `keep-together`, and count again.

**Risk.** It reads more files in each Apply. Measure it with `scripts/benchmark.cs`.

## Part 14: what a real install showed

Four features from one real PoE 2 install, patched by an older version and read on 2026-12-23 without writing to it. The numbers are in [poe2-archive.md](../analysis/poe2-archive.md) and [poe2-patched-files.md](../analysis/poe2-patched-files.md). It is one install of one player, so it shows that a gap exists, not how common it is.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Effects is on and Delirium is off | The Delirium fog is stripped anyway: Effects also changes all four `.ao` files of the Delirium patch. Its sounds and its ash attachment stay | Measured | `delirium-own-switch` |
| A security program blocks a file | Windows says "Access is denied" and does not name the program. The app says "Close the game and retry", or to download PoeRedux again | Read. The Windows error was seen with a test program that uses the app's code, not with the app | `security-block` |
| The game was patched by an older version | The app cannot say which patches are in it | Measured: five patches could be told from the files | `tell-patches` |
| The backup is lost | The only way back is to verify the game files, although originals are still in the game's own bundles | Measured: 13,404 of 20,248 had one clear original | `recover-originals` |

| | Feature | Size |
|---|---|---|
| **Built** | `delirium-own-switch` | S |
| **Next** | `security-block` | S |
| **Later** | `tell-patches` | M |
| **Later** | `recover-originals` | L |

### `delirium-own-switch`: the Delirium switch decides about the fog

**As** a player who left Delirium off, **I want** to see its fog, **so that** the switch means what it says.

**Rules**
- **DO-1** The files that the Delirium patch changes belong to it alone. Effects and Particles leave them as they are, whatever their lists say.
- **DO-2** The paths are in one place in the code, and all three patches use it.
- **DO-3** With Delirium on, the fog files are the same whether Effects and Particles are on or off.
- **DO-4** Black Screen still changes them: it hides everything on purpose.
- **DO-5** The description of Effects says that Delirium fog has its own patch.
- **DO-6** The release notes say that players with only Effects on will see the fog again, and which switch removes it.

**Accepted when**
- *Given* Effects and Particles on and Delirium off, *when* applied, *then* the five Delirium files hold their originals.
- *Given* a game patched by an older version with Effects only, *when* applied again, *then* these files get their originals back.
- *Given* all three on, *then* the five files are byte for byte what Delirium alone makes.
- All of these for both games.

**Check first.** The owner looks in PoE 2 whether the fog shows something a player needs, such as where the encounter ends. If it does, this goes up to **Now**. If players prefer it gone, do DO-5 only and say in the Delirium row that Effects already removes most of it.

**Built** on 2026-12-23, after the owner decided that the fog comes back for players who have Effects on and Delirium off. Not yet tried in a game. Choices made while building it:
- The paths are in `Delirium.Files`. There are six: five in the PoE 2 install that was read, and `fogattachment_debug.ao`, which it did not have. A missing file is skipped.
- Only these files are left alone. Other effects in the same folders still follow the lists of Effects and Particles, so with Particles on the ash can still be missing.

**Relation.** `keep-together` and `effect-presets` change the same lists.

### `security-block`: say when a security program is in the way

**As** a player whose antivirus blocks PoeRedux, **I want** to be told so, **so that** I do not download it again or look for the fault in the game.

**Rules**
- **SB-1** If Windows says that a file was blocked as harmful (errors 225 and 226), the message is: "A security program blocked PoeRedux. Look at its list of blocked files."
- **SB-2** If access is denied although the file is not read-only, no program holds it and the folder can be written, the message says that a security program *may* be the cause. The app does not claim what it cannot know.
- **SB-3** If `oo2core.dll` is there but access to it is denied, the start check does not say "Download PoeRedux again".
- **SB-4** The app never tells players to turn protection off, as in TD-4. It points to the README, which says how to compare the checksum before a file is allowed.
- **SB-5** The app never adds an exception itself, and never tries again under another name or in another way.
- **SB-6** The log has the path and the number of the error, without naming a program.
- **SB-7** A block in the middle of a run is a stopped run: the originals stay recoverable.

**Accepted when**
- Each case of SB-1 to SB-3, made in a test with a loader or stream that throws the error, gives its message.
- *Given* a file that the game holds open, *then* the message is about the game and not about a security program.

**Check first.** Which error the app really gets when a security program blocks `oo2core.dll`. In the test, .NET reported "Access is denied" for a managed file; a native one may differ.

**Built** on 2026-12-23. Access was denied with file permissions, on Windows 11; no real security program was tried. What was found:
- For a native file, .NET reports only that the DLL was not found. The number of the Windows error is in its text, and the app looks for that.
- "Try again" shows here too, for a player who allowed the file while the app was open.
- If a security program removed `oo2core.dll`, Windows says that it is missing, as for a broken download. The app cannot tell these apart, and still says to download it again.

**Relation.** `right-advice` and `apply-preflight` share their texts with this. `trusted-download` has the checksum that SB-4 needs, so build it first.

### `tell-patches`: say which patches are in the game

**As** a player who comes back after months, or who lost the settings, **I want** to see which patches are in the game, **so that** I can apply the same ones again.

**Rules**
- **TP-1** A button, "What is in the game?", starts the check. It does not run at the start, and it only reads.
- **TP-2** With a backup, a patch counts as found if running it on the originals gives bytes that are in the game. This also tells its options, where the default or the saved ones fit.
- **TP-3** Without a backup, only clear signs count, such as emptied effect packs or renamed keys in the area settings. The result then says "probably".
- **TP-4** What does not fit any patch is counted and shown as "not recognised". Nothing is guessed.
- **TP-5** The switches change only when the player clicks "Use these choices".
- **TP-6** The result can go into a `problem-report`.

**Accepted when**
- *Given* a generated install patched with Camera 3.0 and Effects, and settings that were reset, *when* checked with its backup, *then* both are named, and Camera is shown with options that are not recognised, or with 3.0 if that was saved.
- *Given* the same without the backup, *then* no patch is named that was not applied.
- *Given* a clean game, *then* it says that PoeRedux changed nothing.

**Relation.** `applied-state` remembers this from the next Apply on, and is the better answer for everyone who applies again. Build this only if players still ask after it.

### `recover-originals`: use the originals that are still in the game

**As** a player without a backup, **I want** the originals back without downloading, **so that** I can leave or start again quickly.

**Why it could work.** PoeRedux never changes the game's own bundles. It writes new copies and points the index to them, so the old bytes stay until an update rewrites the bundle. The index no longer says which file they were.

**Rules**
- **RO-1** It is offered only when the originals are lost: after Delete backup, or for a game that is patched without a backup here. It never replaces a backup that works.
- **RO-2** It looks only in ranges of the game's own bundles that no file refers to.
- **RO-3** An original counts as found only if the patches turn it into exactly the bytes in the game, no different original does the same, and there are at least as many copies as files.
- **RO-4** The place in the bundle is a hint and never enough. Emptied effect packs are all the same, so they are not recovered by content.
- **RO-5** All other files stay patched and stay listed as lost. Apply goes on refusing them.
- **RO-6** Before anything is written, the app says how many files it can put back and how many need the launcher. The default answer is to cancel.
- **RO-7** It writes in the same order as Restore, with a crash test for each step.

**Accepted when**
- *Given* a generated install without its backup, *when* recovered, *then* every file that was written equals its original, and the others are unchanged.
- *Given* two files with different originals and the same patched bytes, *then* neither is written.
- *Given* a game update that rewrote a bundle, *then* nothing is taken from old ranges for files that the update replaced.

**Check first, before any code.** Compare the 13,404 matches with the hashes in that install's backup list. One wrong match is enough not to build this.

**Recommendation: do not build it yet.** A third of the files, among them all 3,856 emptied effect packs, would still need the launcher, and verifying there brings back the others too. It is worth building only if nearly all files can be recovered with certainty, or if verifying turns out to be a real burden for players.

---

## Part 15: knowing before it matters

Five features about finding a problem before it costs something: before a release, before an Apply, and before the backup is needed. Written on 2026-12-23. "Measured" means that every patch except Black Screen was run in memory on one real PoE 2 install, without writing to it. PoE 1 was not checked.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| A game update changes something a patch needs | Players find out, and report it. The tests use generated files and cannot see it | Read; #41, #61 and #65 are such reports | `game-check` |
| Open the app with a backup that is gone or damaged | The app reads only the list. It shows the files as patched and offers Restore, and the fault shows when an original is needed | Read | `backup-check` |
| Install Windows again, or move to another PC | The README says to restore first. Who forgets has to verify the game files | Read | `backup-to-go` |
| Choose patches | What they will change is known only after Apply has written it | Read | `try-first` |
| Open the kept folders for PoE 2 | 51 of the 169 built-in folders in Effects and 30 of the 123 in Particles are not in the game: both games share the lists | Measured | `lists-that-fit` |

| | Feature | Size |
|---|---|---|
| **Next** | `game-check` | S |
| **Next** | `backup-check` | S |
| **Later** | `backup-to-go` | M |
| **Later** | `try-first` | M |
| **Built** | `lists-that-fit` | S |

**Checked, and no gap.** On that install, each patch that was not applied still found its target: Color Mods, Monster Life Bars, Monster Icons, Atlas Fog, Light, Shadows, Screen Filters and Corpses, with each switch of Light and Screen Filters by itself. This shows that the files are changed, not that the game looks right. Unique Items had nothing selected, and for Particles and Microtransactions only the files were counted.

### `game-check`: test the patches on the real game before a release

**As** the developer, **I want** one command that runs every patch on a real game file without writing, **so that** I find a broken patch before the players do.

**Rules**
- **GK-1** `dotnet run scripts/game-check.cs -- <game file>` opens the file for reading only and shared, so the game may be running. It has no option that writes.
- **GK-2** For each patch, and for each switch by itself, it prints how many files are planned and how many would change. A patch or switch that would change nothing is an error, unless nothing is chosen in it.
- **GK-3** On a patched install it reads the originals from the backup, for reading only. Without a backup it says which patches it could not check, because their files are patched already.
- **GK-4** It lists the built-in folders that are not in the game, and those that are new since the last saved run.
- **GK-5** It lists the files that two patches change, so that an overlap like the one of `delirium-own-switch` is seen.
- **GK-6** `--save` keeps the numbers in `artifacts/`, and the next run shows what changed. The numbers hold no path of the PC.
- **GK-7** The exit code is 1 when there is an error. It is not part of `init.sh`, which must work without a game.
- **GK-8** `clean-state-checklist.md` asks for a run on both games before a release.

**Accepted when**
- *Given* a generated install without the line that a Screen Filters switch looks for, *then* the command names that switch and fails.
- *Given* any run, *then* the game file and the backup folder are the same byte for byte.

**Known.** A trial of this took 23 seconds on the real PoE 2 file.

**Built**, with these choices:
- Unique Items has nothing selected by default, so the check selects every unique that can be marked.
- The exit code is 2 when a file could not be checked, or the check could not run, so that a partly checked game does not pass.
- GK-4: "new" marks a built-in folder that the saved run still found. GK-5: ten files for each two patches are printed, and the number of the rest.
- A patch passes when at least one file would change. Camera and Minimap make several edits without switches, so one that is gone does not show.

**Relation.** `partial-result` tells the player the same after an Apply. This tells the developer before.

### `backup-check`: know that the way back works

**As** a player with thousands of patched files, **I want** to know that my backup is whole, **so that** I do not find out on the day I need it.

**Rules**
- **BC-1** When the app opens, it looks whether every archive that the list names is there and not empty. This opens no archive and takes no time that a player would notice.
- **BC-2** If one is missing, the status bar says: "Part of the backup is missing: 4,210 files cannot be restored. Verify the game files in your launcher."
- **BC-3** BC-1 only reports. It changes neither the list nor the archives, because a drive may just not be connected.
- **BC-4** "Check backup" reads every original that a patched file needs and compares it with its hash, with progress. It can be stopped.
- **BC-5** The result is "All 20,248 originals are good", or the number of missing and damaged ones, with what to do. The log names the first ten.
- **BC-6** Originals without a hash, from old versions, are counted as "cannot be checked", never as good.
- **BC-7** An archive that another program holds open is not damaged. The app says to try again.

**Accepted when**
- *Given* a backup with one archive removed, *when* the app opens, *then* BC-2 shows with the right number, and the backup folder is unchanged.
- *Given* one changed byte in an original, *when* checked, *then* one file is reported and nothing is changed.

**Relation.** `checked-originals` compares an original when it is used, and says that other damage is found later. This finds it. `backup-repair` is for a damaged list.

**Built** on 2026-12-23, and not yet tried on a real backup. Choices made while building it:
- The list goes on naming an archive that is not there, also after a Restore of the rest. Before, the next save forgot it, and an archive that came back was of no use. Delete backup does forget it.
- An archive without a single byte counts as missing.
- Originals of a rebuilt list count as "cannot be checked" too: their hashes were made from the archives.
- Closing the window stops a check.

### `backup-to-go`: take the backup along

**As** a player who installs Windows again, **I want** to keep my backup, **so that** Restore works afterwards.

**Rules**
- **BG-1** "Save a copy" writes the backup of this install to one file in a folder the player chooses. Each original is checked first, and the file is read back.
- **BG-2** "Use a copy" is offered where the app says that the backup is not in this Windows account.
- **BG-3** A copy is accepted only if its number is the one in the mark of the game. For a game without a mark, the patched files must hold bytes that the list knows. Otherwise it says that the copy is from another install.
- **BG-4** A copy never replaces a backup that is there.
- **BG-5** An older copy may lack files that were patched later. Those are listed as lost, as in `lost-backup-guard`, and the app says how many.
- **BG-6** Names in the copy are checked before anything is written: no file lands outside the backup folder.
- **BG-7** The copy has no name of a person or PC. The path of the game is left out.
- **BG-8** The app says once that the copy is only good for this install and only while it is patched.

**Accepted when**
- *Given* a patched game and an empty backup folder, *when* the copy is used, *then* Restore returns every original.
- *Given* the copy of another install, *then* it is refused and nothing changes.
- *Given* a copy with a name such as `..\x`, *then* it is refused.

**Relation.** It is another answer to the open question in `patched-elsewhere`, whether the backup should be in the game folder. Most players should simply restore first, so build it only if they report being stuck.

### `try-first`: see what Apply would do

**As** a careful player, **I want** to see what Apply will change, **so that** I can decide before my game is touched.

**Rules**
- **TF-1** "Try" runs the chosen patches on the originals in memory. It writes nothing to the game or to the backup.
- **TF-2** The result has one line per patch: how many files it would change, or that it finds nothing.
- **TF-3** Below it: how many files in all, how many go back to their originals, and how much room the originals need at most.
- **TF-4** It uses the same code as Apply for finding and changing files, so that the two cannot differ.
- **TF-5** What would stop an Apply, such as damaged originals, is shown the same way here.
- **TF-6** It can be stopped at any time, and the window stays usable.

**Accepted when**
- *Given* any choice of patches on a generated install, *then* the numbers are those of the Apply that follows, and the files are unchanged in between.

**Relation.** `apply-preflight` checks if a run can work, this says what it will do. `game-check` needs the same code, so build that first. Nobody has asked for this one yet.

### `lists-that-fit`: only folders that this game has

**As** a player who looks through the kept folders, **I want** to see only what is in my game, **so that** the list is short enough to read.

**Rules**
- **LF-1** Built-in folders that match no file of the patch in this game are not in the list. A line below says "51 are not in this game", and shows them on a click.
- **LF-2** Folders that the player added are always shown, with the mark of `gone-choices` if they match nothing.
- **LF-3** The number in the header counts what is shown.
- **LF-4** Nothing is removed from the settings or from the built-in lists: a folder that comes back with a league works again.
- **LF-5** Without a game file, or until it is read, the whole list is shown as today.

**Accepted when**
- *Given* a generated install with two of the built-in folders, *then* two are shown and the others are behind the line, and Apply gives the same bytes as before.

**Relation.** `folder-search` reads the same paths and shows numbers per folder. Build this with it.

**Built** 2026-12-23. Choices made while building it:
- The panel does not read the game by itself, as FS-8 of `folder-search` decided. Apply looks for every kept folder anyway, so it remembers those it did not find (`ChoiceMemory.IsAbsent`). A search tells it too. Before both, a line offers "Check".
- The line of LF-1 is a last group, "Not in this game", with its number. It starts closed.
- What was read from the file goes before what the last Apply found. After a game update, the memory can be old until the next Apply or search. This changes only where a folder is shown.
- A folder that the game had once is not in this group: it stays on top with the mark of `gone-choices`.
- The number in the row of the patch, such as "Custom, 94 kept", leaves the missing ones out as well.
- Measured on both real games: PoE 1 has all built-in folders. PoE 2 has no file of the patch for 56 of 169 in Effects and 32 of 123 in Particles. For 51 and 30 of them it has no file at all, as counted before.

---

## Part 16: what players see in the game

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

**Still open.** The same look with Particles on too, which empties other files of the same ground. That is round 5 of [play-check.md](../harness/play-check.md). If the ground can be seen there as well, drop this feature and question 11.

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

**Relation.** It takes over a part of `league-icons` for PoE 2, see the counts there in the [roadmap](roadmap.md#league-icons-encounters-on-the-minimap).

---

## Part 17: what players look for, and proof that it works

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

**Built** on 2026-12-23: [play-check.md](../harness/play-check.md). Nobody has walked through it yet. Choices made while building it:
- There are seven rounds. Environment and Screen Filters are apart, because Environment also turns off the filters of an area. Light is alone: without light, neither shadows nor dark edges can be judged.
- Round 1 hides no effects, so it is also the picture that rounds 4 and 5 are compared with.
- PC-5: the backup cannot be checked before `backup-check` is built. The session starts with a copy of the backup folder and with Restore original instead, which compares every original with its hash since `checked-originals`.
- PC-7 also fails for a patch that is in the list twice and for an id that does not exist.

**Relation.** `game-check` finds out whether a patch still finds its files, without the game. Only `play-check` shows whether the player sees the result.

---

## Part 18: more speed, with a number

Two features about the frame rate, from the upstream issues, the patched files and the game log of one PoE 2 install, read on 2026-12-23. PoE 1 was not measured.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| A player with a weak PC chooses patches | The app and the README cannot say which patch makes the game faster, or by how much. Nobody has measured it | Read; #7, #27, #36 and #60 are about speed | `speed-check` |
| A player wants the effects of monsters gone and their own skills visible | They would have to keep every folder of the players' skills by hand | Read; #5, #36, #60, and #44 for one monster | `monster-effects` |

| | Feature | Can hide a danger | Size |
|---|---|---|---|
| **Next** | `speed-check` | No | S |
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

---

## Part 19: names instead of paths, and less in each other's way

Three features from looking at the window with one real PoE 2 file, and from the history of this repository, both on 2026-12-23.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| The player opens Effects or Particles | A list of 169 or 123 paths, such as `metadata/effects/environment/act5/entrance_portal`. It does not say what a player would see | Seen; #75 asks which folder keeps an effect | `folder-names` |
| Two sessions finish a feature on the same day | Both change the same few files. Of the last 40 commits, 35 changed `feature_list.json` and 34 `requirements.md`. Merging two branches gave conflicts in three files, none of them in code | Measured | `one-file-each` |
| The player chooses the game file, or has just applied | Mod lines, unique items and icons are each read again, about 2 seconds each. Until the icons are there, Monster Icons shows names such as `LootFilterMediumOrangeCircle` | Measured | `open-once` |

| | Feature | Can lose data | Size |
|---|---|---|---|
| **Next** | `one-file-each` | No | S |
| **Built** | `folder-names` | No | M |
| **Later** | `open-once` | No | S |

### `folder-names`: what a kept folder is

**As** a player, **I want** kept folders by what they show, **so that** I can keep or hide one without knowing the files.

**Rules**
- **FN-1** The list has groups, in this order: Bosses, Monsters, Ground, Portals and waypoints, Leagues, Skills, Surroundings, Other. Each shows how many of its folders are kept, and opens with a click.
- **FN-2** A row shows a plain name, with the path below it in small letters.
- **FN-3** Names and groups are a table in the code. A folder that is not in it shows its path only, under Other. The app never makes up a name from a path.
- **FN-4** A name is entered only by someone who saw the effect in the game, or when the folder name leaves no doubt. A comment says which of the two.
- **FN-5** Search finds the name and the path.
- **FN-6** Only the display changes. The saved settings hold the same paths, and Apply gives the same bytes.
- **FN-7** `scripts/check.cs` fails when the table names a folder that is in no built-in list.

**Accepted when**
- *Given* the built-in lists of both games, *when* the panel opens, *then* every folder is in exactly one group.
- *Given* a folder that the player added, *then* it is under Other with its path, and can be removed as today.

**Relation.** `folder-search` finds folders of the game that are not kept yet, and can use the same names. `lists-that-fit` leaves out folders this game does not have. `ground-dangers` and `things-to-find` take their folders out of the list, so build them first.

**Recommendation.** Start with the groups, which can be done from the paths. Names can follow a few at a time.

**Built** 2026-12-23, before `ground-dangers` and `things-to-find`: both wait for a look in the game, and only take rows out of the table later. Choices made while building it:
- All names come from the name of the folder. Nobody looked at them in the game yet. Folders whose name leaves a doubt, such as `tulandashboss`, have a group but show only their path.
- A long list starts closed except Other, where the player's own folders are. A list of up to 12 folders starts open.
- A group opens by itself when a folder in it needs a decision, and when a folder is added to it. It can be closed again.
- A group without folders is not shown.
- `scripts/check.cs` also fails when a built-in folder has no group.

### `one-file-each`: features that do not share a file

**As** a developer with several sessions at work, **I want** each feature in its own file, **so that** merging does not mean solving the same conflict each time.

**Rules**
- **SF-1** Each entry of `feature_list.json` becomes `docs/features/<id>.json`, with the same fields but the id.
- **SF-2** Each part of `requirements.md` becomes `docs/product/parts/NN-name.md`. Build order, rules for every feature and questions stay where they are, and link to them.
- **SF-3** An unreleased change is one file in `docs/changes`, and `scripts/release.cs` puts them together. `CHANGELOG.md` changes only for a release.
- **SF-4** The handoff says what is in progress and what comes next. What is built is in the feature files, not told again.
- **SF-5** `scripts/check.cs` checks the same as today, and that every rule code belongs to one feature only.
- **SF-6** `AGENTS.md`, the clean-state checklist and the rubric name the new places in the same commit.

**Accepted when**
- *Given* two branches that each finish a different planned feature, *when* both are merged, *then* there is no conflict outside the code.
- *Given* the move, *then* no feature, rule or evidence is missing: a script compares the entries before and after.

**When.** Only while no other branch is open, or each of them gets a conflict in every file that moved.

**Known.** The code `SC` is used by two features today. One of them gets a new code with the move.

### `open-once`: read the game file once

**As** a player, **I want** the lists to be there when I open a panel, **so that** I do not wait three times.

**Measured** on a `Content.ggpk` of 155 GB, on one PC, in milliseconds, three rounds:

| Read | Time |
|---|---|
| Opening the file, without reading a list | 1,241 to 1,684 |
| Mod lines | 1,817 to 2,492 |
| Unique items | 1,295 to 1,741 |
| Icon pictures | 1,632 to 1,871 |
| All three at once | 5,049 |

Most of each time is the opening, which is done anew for every list.

**Rules**
- **OO-1** Lists that are needed at the same time are read with one opening.
- **OO-2** After that the file is closed. The app never keeps the game file open while nothing runs.
- **OO-3** A list that fails does not stop the others, and says so as today.
- **OO-4** Until the pictures are there, an icon button shows an empty frame and not a name. Names stay where a picture could not be read.
- **OO-5** After an Apply, the old lists stay visible until the new ones are read.

**Accepted when**
- *Given* the same file and PC, *when* all three are read, *then* it takes less than 3 seconds.
- *Given* an Apply, *when* it ends, *then* Color Mods shows its lines the whole time.

**Limit.** This saves seconds, and nobody has complained. Build it when one of these panels is changed anyway.

## Part 20: the app updates itself

### `self-update`: one click to the new version

**As** a player, **I want** the app to bring itself up to date, **so that** I do not have to find, download and replace a file after each release.

**Rules**
- **SU-1** At the start the app asks GitHub for the newest release of `runninghorseq/FugaPoeRedux`. If it is newer, the "Update" button shows. Drafts and pre-releases do not count.
- **SU-2** The app installs only the file that `release.yml` makes: with that name, from that project, and with a SHA-256 from GitHub. For anything else, the button opens the page of the release, as before.
- **SU-3** The download goes next to the program and is compared with the hash. A wrong one is deleted, and the program is not touched.
- **SU-4** Nothing is downloaded or changed before the player says yes. The question names the size, and says that choices and backups stay.
- **SU-5** The new program takes the name of the old one, so that shortcuts work. The old one is kept until the new one has started. If the new one cannot be put in place or started, the old one is put back.
- **SU-6** It is not possible during an Apply or Restore. The choices and the window size are saved before the new program starts. Closing the window during a download is allowed and changes nothing.
- **SU-7** After a failure the app says why, still works, and opens the page of the release.
- **SU-8** The new program waits until the old one has closed. Without this, the rule of `one-window` would close both: the new one would show the old window and end.

**Accepted when** *given* version 1.2.5 on Windows and a published 1.2.6, *when* the player clicks Update and says yes, *then* 1.2.6 runs with the same choices, and the old file is gone.

**Decided** by the owner on 2026-12-23: updates come from the fork and not from upstream, whose releases do not have its changes.

**Built** on 2026-12-23, and not yet tried with a real release. Know this:
- The first version with this feature must be downloaded by hand. The upstream app does not lead to the fork.
- The hash finds a damaged download. It does not protect against someone who can publish releases of the fork: they decide what every player's app installs. Protect that GitHub account with two-factor login.
- If a new version starts but then crashes, the player has to download the version before by hand.
- Between two renames the program has no file under its own name. A power cut in that moment leaves only `PoeRedux.exe.old`.

**Relation.** `update-notes` can put the text of the release into the question of SU-4. `trusted-download` is about the first download.

## Part 21: the new design

Seven features that turn the [design](../design/ui-ux-design.md) of 2026-12-23 into steps that can be built one by one: English and Vietnamese, a Basic and an Advanced mode, a setup in two steps, and a black and gold look. `two-languages`, `quiet-status` and `quick-presets` are built. Rules such as PR-1 are in the design. They hold here and are not repeated; the rules below add what is needed to build, test and release each step.

**The problem.** A new player sees 17 or 18 patches and an empty path box, all in English. Where new players give up was not measured.

**What it should reach**
1. A new player gets to a first Apply without help.
2. A player who knows the app loses nothing: no choice, no option, no extra click in daily use.
3. Every text is in English or Vietnamese.
4. The app never promises more safety than it has.

**How we know.** The app sends nothing, so nothing is counted. Three players who do not know the app try it on a copy while someone watches, two of them in Vietnamese. Each step is released by itself, so that a problem can be traced to it.

**Not part of it:** new patches, a light theme, a third language, Vietnamese names for mod lines and items (`own-language`), and anything that loads from the internet.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `two-languages` | L | Nothing |
| **2** | `quiet-status` | S | Nothing |
| **3** | `quick-presets` | S | The owner's word on Balanced |
| **4** | `basic-mode` | M | `quick-presets`, `quiet-status` |
| **5** | `first-setup` | M | Nothing |
| **6** | `gold-style` | M | The owner's word on the name |
| **Later** | `max-fps` | S | A look at `effect-presets` in the game, `corpse-boss-revive`, and a number from `speed-check` |

`two-languages` comes first because every later text is then written once, in both languages. It is also the largest: a rough count finds about 350 texts in the code and the views, with the notes, the details, the questions and the reports.

### `two-languages`: English and Vietnamese

**As** a Vietnamese player, **I want** the app in my language, **so that** I understand a warning before I click.

**From the design:** VI-1 to VI-4, the table of states, and "Building it in Avalonia".

**Rules**
- **LG-1** EN and VI are in the header of today's window. A click changes every text at once, also the last result in the status bar. No restart.
- **LG-2** At the first start the language is that of Windows if it is Vietnamese, and otherwise English. After a click, the choice is saved.
- **LG-3** A change during an Apply or Restore never stops or repeats it.
- **LG-4** An error without a known cause gets a translated first sentence, then the English text of the program.
- **LG-5** The language changes only what is shown. Numbers in game files, settings and the log stay as they are today.
- **LG-6** "Copy report" shows its window in the chosen language, but the report itself is in English, because the people who read issues need it.
- **LG-7** A test fails when a text is missing in one language, or when both do not have the same placeholders.

**Accepted when**
- *Given* each state in the design's table, *when* the language changes, *then* no text of the other language is left.
- *Given* the same choices, *when* Apply runs once in each language, *then* the game files are the same, byte for byte.
- A player who speaks Vietnamese has read every text.

**Hard part.** Results and errors are finished English sentences today, some of them made in `PoeRedux.Core`. They must become a key with values first. That step changes nothing the player sees, so do it as a commit of its own.

**Built (2026-12-23).** A text is a `Phrase`: the English words are the key, and the values stay apart from it. `Vietnamese.cs` has the other language. Zoom and other values that the player sets keep the point in both languages, as the box shows them. Texts that only a Debug build draws are not checked by the test.

**Check first.** Whether the trimmed exe can read the language of Windows. `Program.cs` sets English for the whole program, so that the patches write numbers with a point: LG-5 depends on that staying so.

### `quiet-status`: one place for what helps now

**As** a player, **I want** the status bar to offer only what fits the moment, **so that** I see the right button and do not delete my backup by mistake.

**From the design:** MN-1 to MN-5 and ST-5 to ST-8.

**Rules**
- **QS-1** It is built in the window of today, before Basic, so that both modes get the same status bar.
- **QS-2** Every action that the status bar has today stays reachable by mouse and keyboard. None is lost in the move.
- **QS-3** Delete the backup asks first, as today, and is never the item that has the focus when the menu opens.
- **QS-4** After an error, Copy report shows in the place of ST-5, not only in the menu.

**Accepted when**
- *Given* each state in the design's table, *then* the buttons are the ones in brackets there, and only of one kind.
- *Given* a patched game and nothing that waits, *then* Apply is quiet, still works, and "Problem in the game?" shows.
- *Given* 1000 by 540 in Vietnamese and the longest text, *then* no button is cut off.

**Relation.** It moves the buttons of `backup-check`, `leave-clean`, `problem-report` and `undone-on-purpose`. Their rules stay.

### `quick-presets`: a good start with one click

**As** a new player, **I want** a sensible set of patches, **so that** I see a result before I learn each one.

**From the design:** PR-1 to PR-7, with Balanced, Info Only and Custom.

**Rules**
- **QP-1** The choice that Custom brings back is saved for each game, so that it is still there after a restart.
- **QP-2** A second preset does not replace that choice: Balanced, then Info Only, then Custom gives the player's own patches.
- **QP-3** If a patch of a preset does not exist for the game, it is left out, and the preset still shows as active.
- **QP-4** Until `basic-mode` is built, the presets are in one row above the patches.
- **QP-5** A preset is a change like any other: the rows show what is not applied yet (`applied-state`). While `find-bad-patch` runs, the presets are off, as all choices are.
- **QP-6** An older version that reads the settings finds the patches that were on last.

**Accepted when**
- *Given* own patches, zoom and colors, *when* Balanced, Info Only and Custom are clicked, *then* the choices and options are the same as before.
- *Given* Balanced, *when* one patch is turned off by hand, *then* Custom is marked.

**Built (2026-12-23).** The set for Custom is the one that was on when a preset was clicked. With no patch on there is nothing to bring back, so Custom stays off. When the status bar shows something that the player has to act on, a preset does not replace it, and Undo is not offered then.

**Relation.** This takes the place of `starter-set`, which is closed. The choices Clean, Safe and Custom of `effect-presets` are for one patch; these are for all patches. Both say "Custom". If players confuse them, this one gets another name.

### `basic-mode`: four cards instead of 18 patches

**As** a player who wants a clearer game, **I want** to see only what most people need, **so that** I am done in a minute.

**From the design:** MO-1 to MO-10, AD-1 to AD-6, FD-1 to FD-3 and SZ-1.

**Rules**
- **BM-1** The names in the line of MO-2 are links: a click opens Advanced with that patch selected.
- **BM-2** Every control in Basic uses the same choice as its row in Advanced. There is no second copy that could differ.
- **BM-3** "Show all" turns off all ten patches of MO-3. If patches other than Shadows and Delirium go off with it, the status bar names how many and offers Undo.
- **BM-4** The number of patches in "Advanced: all 17 patches" comes from the catalog of the chosen game.
- **BM-5** The status bar and the menu are those of `quiet-status`, the same in both modes.
- **BM-6** What needs Advanced, such as a warning about a kept folder, says so in Basic with a link.

**Accepted when**
- *Given* Black Screen on in Advanced, *when* Basic opens, *then* it is named there as a warning.
- *Given* settings from 1.2.4, *when* the new version opens, *then* it is in Advanced with the same choices.
- *Given* a change of mode and back, *then* the saved settings differ only in the mode.
- *Given* 1000 by 540 in Vietnamese, *then* every control in Basic can be reached.

**Built (2026-12-23).** `MainWindowViewModel.Basic.cs` holds no choice of its own: it shows the rows of Advanced. Choices made while building it:
- Shadows or Delirium alone is the level Custom, so the line of MO-2 then names it. With the level Clearer it does not, because the card shows both.
- The names of BM-1 and the warnings of BM-6 are two lines. BM-6 covers folders, lines and unique items that are gone, a patch with nothing chosen, and what Effects and Particles say about each other.
- Undo after a level is that of the presets. As there, it is not offered when the status bar shows something that the player has to act on.
- The presets stay in one row above the cards. Their summaries came with `preset-summary`.
- The switch between the modes is hidden during the setup, where a click would change nothing that can be seen.
- The slider and the sketch follow `zoom-preview`, except ZP-5, which needs `zoom-limit`. Nobody has compared the sketch with the game yet, so that feature stays open.

### `first-setup`: the game, then its file

**As** a new player, **I want** to be led to my game file, **so that** I do not have to know what `_.index.bin` is.

**From the design:** WZ-1 to WZ-6 and HD-1 to HD-4.

**Rules**
- **SW-1** A saved file that is gone, such as on an unplugged drive, does not open the setup: the player's choices stay in view, and the search of `find-game` runs as today. The setup opens only for a game that never had a file.
- **SW-2** "Look around first" closes the setup without a file. Apply stays off, and the status bar says why.
- **SW-3** Step 2 says which file to look for: `Content.ggpk` for the standalone client, `Bundles2\_.index.bin` for Steam and Epic.
- **SW-4** "Change" beside the path opens step 2 for the chosen game. Escape and Back leave everything as it was.
- **SW-5** The setup writes nothing into the game, and Apply never starts by itself.

**Accepted when**
- *Given* one Steam install and no settings, *when* the app starts, *then* two clicks lead to the patches with the right file.
- *Given* settings from 1.2.4 with a file, *when* the app starts, *then* there is no setup.
- *Given* the other game's file in step 2, *then* one click switches to that game and keeps the file.

**Built** on 2026-12-23, tested with made-up launcher files only. Where it says more than the rules:

- WZ-1: settings that could not be read do not tell whether the game had a file. The setup stays closed then, and the search of `find-game` fills the file in as before, because a choice in the setup would replace those settings (SC-5 of `save-choices`).
- WZ-2: this takes the place of FG-4 and FG-5 for a game that never had a file. Both stay as they were for a file that is gone.
- WZ-4: the file is opened for reading to see which game it is from. "Switch to PoE 2" closes the setup with that file, and the first game keeps its own.
- SW-2: a game that the player only looks around in does not open the setup again until the next start.
- HD-4: the launcher shows only after a search found the file since the start. The app does not search when the saved file works (FG-1).

### `gold-style`: the look of FunGaming VN

**As** the owner, **I want** the app to look like our site, **so that** players know who made this version.

**From the design:** SY-1 to SY-4, AC-1, AC-2 and the header.

**Rules**
- **GS-1** All colors come from `App.axaml`. No view has its own.
- **GS-2** A test computes the contrast of each pair of text and ground, and fails below 4.5 to 1. A gold button must hold this over its whole width: the gradient of the first draft ended in `#A16207`, which has 4.1 with black text.
- **GS-3** Fonts are in the exe or come from Windows. Nothing is loaded from the internet.
- **GS-4** If the app carries the name FunGaming VN, it says "Based on PoeRedux by Gineticus", and the MIT license with its copyright notice comes with it.
- **GS-5** The name of the exe, the settings folder and the backup folder stay `PoeRedux`. Otherwise players lose their backups, and `self-update` stops working.

**Accepted when** all states are drawn in both languages at 1100 by 720 and 1000 by 540, and the owner has looked at them on Windows.

**Check first.** How much the fonts add to the exe of 23 MB. Without a clear gain, Segoe UI stays.

### `max-fps`: hide more, knowing what it costs

**As** a player with a slow PC, **I want** one click for the most frames, **so that** I do not choose among effects I do not know.

**Rules**
- **MF-1** It is Balanced with Environment, Light, Screen Filters, Loading Screen, and the Safe choice of `effect-presets` for Effects and Particles. Corpses joins only after `corpse-boss-revive`.
- **MF-2** Before the first use it says what may be missed, in one sentence with real examples.
- **MF-3** The name promises frames only if a measurement on a real PC showed them. Otherwise it gets another name.
- **MF-4** The dangers named in EP-6 stay visible in both games.

**Accepted when** the owner has played a boss and a map in each game with it, and nothing from EP-6 was hidden.

### Decisions for this part

1. **The name.** May the app carry the name and mark of FunGaming VN? Recommended: yes, with GS-4.
2. **Balanced.** Are Camera, Minimap, Color Mods, Monster Icons, Shadows and Delirium right? The owner plays, so the owner decides.
3. **Who reads the Vietnamese texts** before a release?

---

---

## Part 21: taskbar progress, colorblind mod palette, unapplied guard, and install badges

Four quality-of-life and safety features for background runs, colorblind accessibility, closing with pending edits, and multi-install clarity.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `install-status-badges` | S | `backup-per-install`, `first-setup` |
| **2** | `unapplied-changes-guard` | S | `applied-state` |
| **3** | `mod-color-palette` | S | `clear-colors` |
| **4** | `taskbar-progress-and-flash` | S | Nothing |

### `install-status-badges`: show patched state on each detected install

**As** a player with both Steam and Standalone installs (or PoE 1 and PoE 2), **I want** to see which install is already patched right in Step 2 of the setup wizard, **so that** I pick the right one immediately.

**Rules**
- **IS-1** Each detected install row in Step 2 checks `BackupStore.Find` (read-only, no archive open) and shows `Patched` / `Đã vá` or `Untouched` / `Chưa vá`.
- **IS-2** Never delays Step 2 rendering; if a drive is slow, badges populate asynchronously.

**Accepted when** *given* one patched Steam install and one untouched Standalone install, *when* Step 2 opens, *then* Steam shows `Patched` and Standalone shows `Untouched`.

### `unapplied-changes-guard`: warn when closing with unapplied edits

**As** a new player who toggled patches in Basic mode and closed the window, **I want** a reminder if I never clicked Apply, **so that** I do not launch the game expecting changes that were not written.

**Rules**
- **UC-1** When closing the window while idle and `applied-state` shows pending changes on a valid game path, ask: "You have unapplied changes. Apply before closing?" (`Apply & Close` / `Close anyway` / `Cancel`).
- **UC-2** Includes a "Don't ask again" checkbox saved in `settings.json`.
- **UC-3** Never blocks closing during `cancel-apply` rules (which have their own dialog).

**Accepted when** *given* a valid install and a newly toggled patch, *when* the user clicks Close, *then* UC-1 appears; if "Don't ask again" is checked, subsequent closes do not prompt.

### `mod-color-palette`: colorblind-friendly preset for Color Mods

**As** a player with red-green color vision deficiency, **I want** a one-click colorblind-safe palette in Color Mods, **so that** Dangerous and Good map mods look unmistakably different.

**Rules**
- **MC-1** Color Mods offers a **Colorblind-safe palette** button (e.g. Orange/Vermilion for Dangerous, Sky Blue for Good, Purple for Annoying) alongside **Reset colors only** (leaving custom mod-line group assignments intact).
- **MC-2** Saved in `settings.json` just like any custom group color.

**Accepted when** clicking **Colorblind-safe palette** updates the 5 group colors and live preview without changing which mod lines belong to which group.

### `taskbar-progress-and-flash`: Windows taskbar progress and completion flash

**As** a player who alt-tabs while `Content.ggpk` is being patched, **I want** the Windows taskbar icon to show progress and flash when done, **so that** I know when I can launch the game.

**Rules**
- **TP-1** During `Apply`, `Restore`, or `BackupCheck`, update the Windows taskbar progress (`ITaskbarList3` / Avalonia platform handle) in sync with the status bar progress.
- **TP-2** When the run finishes (success or error) and the window is not active, flash the taskbar button once and clear the progress bar.
- **TP-3** No-op on macOS/Linux (never throws).

**Accepted when** minimizing the window during a simulated Apply shows progress on the Windows taskbar and flashes once on completion.

---

## Part 22: renderer diagnostics, reset all, unique bulk import, and offline changelog

Four features for richer crash diagnostics, faster bulk configuration, and offline release notes.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `system-info-in-report` | S | `problem-report` |
| **2** | `reset-all-settings` | S | `two-languages` |
| **3** | `unique-items-bulk-import` | S | `missing-uniques` |
| **4** | `changelog-in-app` | S | `two-languages` |

### `system-info-in-report`: include GPU and PoE renderer in crash reports

**As** a maintainer reading a game crash report, **I want** to know whether the player uses DX11, DX12, or Vulkan and which GPU they have, **so that** shader crashes can be diagnosed without follow-up questions.

**Rules**
- **SI-1** Read `renderer_type` (DX11/DX12/Vulkan) from the selected game's `production_Config.ini` (read-only, ignore if missing), plus GPU adapter name and free space on the game drive.
- **SI-2** Include these lines in the Diagnostic Report and Game Crash Bundle; never include account email, character names, or Windows username.

**Accepted when** *given* a `production_Config.ini` with `renderer_type=DirectX12`, *when* the report is generated, *then* `Renderer: DirectX12` appears and no personal fields are included.

### `reset-all-settings`: reset all patches for the current game at once

**As** a player who experimented with many patches, **I want** a single "Reset all" action for the current game, **so that** I do not have to reset 18 patches one by one or delete `settings.json`.

**Rules**
- **RA-1** Confirm before resetting, then turn off all patches and restore default options for the selected game only.
- **RA-2** Never touches the other game's settings, `GamePath`, language, UI mode, or any backups on disk.

**Accepted when** *given* modified PoE 1 and PoE 2 settings, *when* Reset all runs on PoE 1, *then* PoE 1 returns to defaults while PoE 2 settings and `GamePath` remain unchanged.

### `unique-items-bulk-import`: paste a list of unique names to select them

**As** a player following a build or farming guide, **I want** to paste a list of unique item names into Unique Items, **so that** I do not have to search and click 30 items one by one.

**Rules**
- **UI-1** A **Paste list / Dán danh sách** action accepts newline- or comma-separated unique names, matches case-insensitively against the loaded game catalog, and selects all matches.
- **UI-2** Reports `"Selected 18 items (2 not found: ...)"` without failing or adding invalid names to settings.

**Accepted when** pasting 3 valid unique names and 1 invalid name selects the 3 valid items and reports the 1 unmatched name.

### `changelog-in-app`: view release notes offline inside the app

**As** a player who just updated PoeRedux, **I want** to read what changed in this version inside the app, **so that** I know which game-update fixes are included.

**Rules**
- **CL-1** Bundles `CHANGELOG.md` as an embedded asset (zero network calls) and opens it from the Help / `…` menu under **What's New / Có gì mới**.
- **CL-2** Shows the current version's section at the top with clean scrollable plain text.

**Accepted when** opening **What's New** offline displays the current version's changelog section without any network request.

---

## Part 23: launch shortcut, kept-folder diff badges, backup timestamp, and minimap themes

Four quality-of-life features for launching the game after Apply, auditing kept folders, tracking backup verification, and picking minimap colors.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `launch-game-shortcut` | S | `find-game` |
| **2** | `folder-sweep-diff-preview` | S | `keep-together` |
| **3** | `backup-check-timestamp` | S | `backup-check` |
| **4** | `minimap-color-presets` | S | Nothing |

### `launch-game-shortcut`: launch PoE 1 or PoE 2 right after Apply

**As** a player who just finished applying patches, **I want** a one-click **Launch Game** button right in the post-Apply status bar or toast, **so that** I can jump straight into Wraeclast.

**Rules**
- **LA-1** After a successful `Apply` or `Restore` when the game is not already running, offer **Launch PoE 1 / Launch PoE 2** (`Chạy PoE 1 / Chạy PoE 2`).
- **LA-2** Uses `steam://rungameid/238960` (PoE 1) / `steam://rungameid/2694490` (PoE 2) for Steam installs, or launches the standalone `.exe` in the game folder.
- **LA-3** Disabled while `IsBusy` or if the launcher/exe cannot be resolved.

**Accepted when** *given* a Steam or Standalone install after Apply, *when* Launch is clicked, *then* the right launcher URI or executable is invoked.

### `folder-sweep-diff-preview`: highlight custom vs default kept folders

**As** a player who customized kept folders in `Particles`, `Effects`, or `Microtransactions`, **I want** to see which folders I added or removed compared to the built-in safe list, **so that** I know what differs from default.

**Rules**
- **FD-1** In `FoldersView`, badge user-added folders as `Custom / Tự thêm` and unchecked built-in safe folders as `Removed / Đã bỏ`.
- **FD-2** Provide a **Reset kept folders** action per patch that restores the built-in safe list without affecting other patches.

**Accepted when** adding one custom folder and unchecking one built-in folder marks both with the right badges, and Reset restores the defaults.

### `backup-check-timestamp`: remember and show when originals were last verified

**As** a player preparing for a new league, **I want** to see when I last ran `Check backup`, **so that** I know whether my backup has been verified recently.

**Rules**
- **BT-1** When `backup-check` finishes with all originals valid, record `LastVerifiedUtc` for that install.
- **BT-2** Show `"Last verified: <date/relative>"` in the `…` menu / Backup info tooltip (`"Never verified"` if never run).

**Accepted when** running `Check backup` updates the displayed timestamp and persists it across restarts.

### `minimap-color-presets`: one-click color themes for Minimap

**As** a player configuring `Minimap`, **I want** ready-made high-contrast color themes for floor, edges, and exploration boundary, **so that** I do not have to tune four RGBA pickers manually.

**Rules**
- **MP-1** `MinimapView` offers 4 one-click themes (*Default*, *High-Contrast Cyan/Gold*, *Neon Green/Magenta*, *Subtle Dark*) that populate the existing color and opacity properties.
- **MP-2** Manual edits afterward keep working as today and save normally in `settings.json`.

**Accepted when** clicking a theme updates all 4 Minimap color controls and changes the row summary immediately.

---

## Part 24: Steam VDF discovery, Color Mods batch group, GGPK notice, and CLI apply

Four features for finding custom Steam libraries, bulk-assigning Color Mods groups, advising on Standalone GGPK bloat, and headless CLI re-apply.

| | Feature | Size | Needs first |
|---|---|---|---|
| Closed | `steam-library-vdf-parser` | S | `find-game` |
| **2** | `color-mods-batch-group` | S | `bulk-select` |
| **3** | `ggpk-bloat-notice` | S | `help-guide-sheet` |
| **4** | `cli-apply-restore` | M | `quick-apply`, `running-game-guard` |

### `steam-library-vdf-parser`: find PoE in any custom Steam library folder

Closed on 2026-12-23: [`find-game`](#find-game-fill-in-the-game-file) already does it. It reads every library in `libraryfolders.vdf`, and `FindGameTests` has a second library, a broken list and a missing one.

### `color-mods-batch-group`: assign all filtered mod lines to a group at once

**As** a player setting up `Color Mods` for a new league, **I want** to filter `"reflect"` or `"cannot regenerate"` and set every matching line to `Dangerous` in one click, **so that** I do not change dozens of dropdowns one by one.

**Rules**
- **MR-1** `ColorModsView` offers a **Set filtered to...** group picker (`Dangerous`, `Annoying`, `Good`, `Great`, `Neutral`, `Uncolored`) that applies only to the currently filtered lines.
- **MR-2** Updates the summary count and `settings.json` immediately; `Reset` restores defaults as today.

**Accepted when** filtering `"reflect"` and choosing `Dangerous` updates all matching lines without changing un-filtered lines.

### `ggpk-bloat-notice`: advise Standalone users on GGPK fragmentation

**As** a Standalone client player, **I want** to know if repeated patches/updates have left `Content.ggpk` fragmented, **so that** I know when to run GGG's defrag/PackCheck.

**Rules**
- **GD-1** Track successful `Apply` count on `Content.ggpk` in `backup.json` (or measure unused hole bytes if available).
- **GD-2** Show a non-blocking informational tip in the Help / Backup details after many cycles (`"Standalone Content.ggpk may grow over time; run GGG's defrag if needed"`), never modifying `Content.ggpk` automatically.

**Accepted when** the tip appears only for Standalone `Content.ggpk` installs and never blocks Apply or Restore.

### `cli-apply-restore`: headless `--apply` and `--restore` commands

**As** a power user who wants a desktop shortcut after game updates, **I want** `PoeRedux.exe --apply --game poe1` to run my saved patches without opening the window, **so that** re-patching takes one double-click.

**Rules**
- **SA-1** Support `--apply` and `--restore` with `--game poe1|poe2` (using the saved `GamePath` and `settings.json`).
- **SA-2** Enforces every safety invariant (`running-game-guard`, `lost-backup-guard`, `checked-originals`, `unknown-bytes`, `patched-elsewhere`) and writes to `RunLog`.
- **SA-3** Exits with `0` on success and non-zero with a concise message on any block or error.

**Accepted when** running `--apply --game poe1` on a test install applies saved patches, writes a `RunLog`, and returns exit code `0`.

---

## Part 25: Epic manifest discovery, corpse keep-options, settings export, and update skip

Four features for custom Epic Games install paths, safer corpse hiding, full settings portability, and remembering skipped updates.

| | Feature | Size | Needs first |
|---|---|---|---|
| Closed | `epic-manifest-finder` | S | `find-game` |
| **2** | `corpse-keep-rare-boss` | S | `corpse-boss-revive` |
| **3** | `settings-json-export` | S | `settings-recovery` |
| **4** | `skip-update-version` | S | `update-notes` |

### `epic-manifest-finder`: find PoE in custom Epic Games Store folders

Closed on 2026-12-23: [`find-game`](#find-game-fill-in-the-game-file) already does it. It reads Epic's `.item` files, and `FindGameTests` has installs of both games, broken files and a PC without Epic.

### `corpse-keep-rare-boss`: keep Rare and Unique monster corpses visible

**As** a player using `Corpses` for FPS who plays a corpse-targeting build or wants boss bodies visible, **I want** a switch to hide only Normal/Magic corpses, **so that** Rare and Boss corpses stay visible.

**Rules**
- **CE-1** Add a `Keep Rare & Boss corpses` (`Giữ xác Quái hiếm & Boss`) toggle to `Corpses` (off by default to preserve existing behavior).
- **CE-2** Persisted in `settings.json` only when non-default.

**Accepted when** enabling the toggle leaves Rare/Unique monster `.ot` corpse settings unchanged while hiding Normal/Magic corpses.

### `settings-json-export`: export and import portable settings files

**As** a player moving to a new PC with extensive `Color Mods` and `Unique Items` lists, **I want** to export and import my full `settings.json` without local file paths, **so that** I keep every customization.

**Rules**
- **SE-1** **Export Settings (.json)** writes patch selections and options (omitting `GamePath`, `WindowSize`, and machine-specific state).
- **SE-2** **Import Settings (.json)** validates via `JsonNode`, ignores unknown/invalid keys without throwing, and saves cleanly.

**Accepted when** exporting from PC A and importing on PC B transfers all `Color Mods` and `Unique Items` choices while keeping PC B's `GamePath`.

### `skip-update-version`: remember a skipped release version

**As** a player who chose to skip a release, **I want** PoeRedux to remember that skipped version across restarts, **so that** the Update button stays quiet until a newer version arrives (`UN-6`).

**Rules**
- **US-1** Clicking **Skip this version / Bỏ qua bản này** saves `SkippedUpdateVersion` in `settings.json`.
- **US-2** At startup, if GitHub's newest tag matches `SkippedUpdateVersion`, hide the Update pill; a newer tag clears it and shows again.

**Accepted when** skipping `v1.2.5` hides the button on restart, and a mock `v1.2.6` release shows it again.

---

## Part 26: release checksums, SmartScreen guidance, unique list export, and color contrast

Four features for verifiable downloads, Windows Defender/SmartScreen troubleshooting, sharing curated unique lists, and readable custom mod colors.

| | Feature | Size | Needs first |
|---|---|---|---|
| Closed | `release-sha256-checksums` | S | `safe-release` |
| **2** | `antivirus-false-positive-help` | S | `help-guide-sheet` |
| **3** | `unique-items-copy-list` | S | `unique-items-bulk-import` |
| **4** | `mod-color-contrast-check` | S | `clear-colors` |

### `release-sha256-checksums`: publish SHA-256 checksums with every release

Closed on 2026-12-23: [`trusted-download`](#trusted-download-know-that-the-file-is-the-real-one) already does it. `release.yml` adds the `.sha256` file and puts the hash in the notes. There is no `certutil` command: the README has one for PowerShell, and the notes point to it.

### `antivirus-false-positive-help`: clear SmartScreen and Controlled Folder Access guide

**As** a Windows user whose Defender or SmartScreen blocks an unsigned `.exe`, **I want** clear, honest steps in Help and README, **so that** I know how to verify the SHA-256 hash and allow it safely.

**Rules**
- **AV-1** Help sheet and README include a bilingual **SmartScreen & Antivirus** section covering: verifying the GitHub SHA-256 hash, SmartScreen ("More info → Run anyway"), and Windows Controlled Folder Access exclusions.
- **AV-2** Never tells the user to disable Windows Defender completely.

**Accepted when** the section appears in both `EN` and `VI` in the Help sheet and passes a manual readability check.

### `unique-items-copy-list`: copy selected unique names as plain text

**As** a player who curated a list of valuable uniques, **I want** one click to copy their names as plain text, **so that** I can share them with friends or re-import them later.

**Rules**
- **UE-1** `UniqueItemsView` adds **Copy list / Sao chép danh sách** beside **Paste list**, copying one selected unique name per line.
- **UE-2** Disabled when zero uniques are selected; shows a localized toast on copy.

**Accepted when** selecting 5 uniques and clicking Copy puts those 5 exact names on the clipboard, one per line.

### `mod-color-contrast-check`: warn on unreadable dark mod colors

**As** a player customizing `Color Mods` colors, **I want** a warning if I pick a color too dark to read on PoE's tooltip background, **so that** dangerous map mods do not become invisible.

**Rules**
- **CC-4** Compute WCAG contrast ratio of each group's color against PoE's dark tooltip background (`#0C0E14`).
- **CC-5** If contrast `< 3.0`, show a subtle warning badge (`Low contrast / Tương phản thấp`) next to that group's color picker without blocking saving.

**Accepted when** setting `Dangerous` to `#181818` shows the warning badge, and resetting to default red clears it.

---

## Part 27: Oodle auto-locate, Monster Icons quick pills, live ETA, and manual update check

Four features for smoother Oodle loading, faster Monster Icons setup, clearer Apply progress feedback, and on-demand update checks.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `oodle-dll-auto-locate` | S | `start-check`, `find-game` |
| **2** | `monster-icons-presets` | S | `two-languages` |
| **3** | `apply-time-estimate` | S | Nothing |
| **4** | `manual-update-check` | S | `self-update` |

### `oodle-dll-auto-locate`: find Oodle DLL in the detected PoE folder if missing

**As** a player who extracted only `PoeRedux.exe`, **I want** PoeRedux to locate `oo2core_*.dll` from my installed Path of Exile folder if needed, **so that** I do not hit a missing-DLL error.

**Rules**
- **OD-1** If `OodleCheck` fails to find `oo2core.dll` beside `PoeRedux.exe`, check the selected `GamePath` folder (and `GameFinder` folders) for `oo2core_*.dll` and load it read-only from there.
- **OD-2** Never copies or modifies anything inside the game folder; falls back to `OodleProblem` (`start-check`) if none is found or if VC++ runtime is missing.

**Accepted when** *given* a Windows folder with `PoeRedux.exe` alone and a mocked game folder containing `oo2core_9_win64.dll`, *when* the app starts, *then* `OodleProblem` is null.

### `monster-icons-presets`: one-click quick pills in Monster Icons

**As** a player configuring `Monster Icons`, **I want** quick pills for *Bosses & Rares* and *League Objects*, **so that** I do not have to toggle 20+ switches individually.

**Rules**
- **MI-1** `MonsterIconsView` offers 3 quick pills: **Bosses & Rares**, **+ League Objects**, and **Clear all**, updating switches and `Summary` immediately.
- **MI-2** Leaves chosen custom icons per row intact.

**Accepted when** clicking **Bosses & Rares** enables Boss and Rare monster switches and updates the tile summary count.

### `apply-time-estimate`: show remaining time estimate during Apply and Restore

**As** a player patching a large `Content.ggpk` on an HDD, **I want** to see an estimated remaining time beside the progress bar, **so that** I know how long to wait.

**Rules**
- **AT-1** Once `Apply` or `Restore` passes `10%` progress (or using the previous run's duration for that install), display `~Ns remaining` / `còn ~Ns` in the status bar.
- **AT-2** Clamps/smooths estimates so it never jumps wildly or shows negative seconds.

**Accepted when** a simulated 10-second Apply displays a monotonically decreasing ETA in both `EN` and `VI`.

### `manual-update-check`: check for updates on demand from the menu

**As** a player who left PoeRedux open or was offline at startup, **I want** a **Check for updates** button in the menu, **so that** I can check without restarting.

**Rules**
- **UM-1** Adds **Check for updates / Kiểm tra cập nhật** in the `…` / Help menu, calling `GitHubUpdateChecker`.
- **UM-2** Shows `"Up to date (vX.Y.Z)"` in a toast/notice if no newer release exists, or triggers the `Update X.Y.Z` flow if one does.

**Accepted when** clicking **Check for updates** with a mocked current release shows the localized up-to-date message.

---

## Part 28: read-only file guard, unique tier preset, log size cap, and bilingual render CI

Four features for Windows file-attribute safety, faster Unique Items setup, bounded log storage, and automated bilingual UI screenshot checks.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `read-only-file-guard` | S | `admin-permission-check` |
| **2** | `unique-boss-drops-preset` | S | `missing-uniques` |
| **3** | `log-folder-size-cap` | S | `true-log` |
| **4** | `render-mode-bilingual-ci` | S | `two-languages`, `basic-mode`, `first-setup` |

### `read-only-file-guard`: built

Its rules, RO-1 and RO-2, are after [`apply-preflight`](#apply-preflight-check-before-writing), whose first check it is.

### `unique-boss-drops-preset`: one-click Boss & High-Value Uniques preset

**As** a new player opening `Unique Items`, **I want** a quick preset that selects notable boss and high-tier uniques, **so that** I get useful minimap icons without curating hundreds of items.

**Rules**
- **UT-1** `UniqueItemsView` adds a **Select Boss & Pinnacle Uniques** button that selects matching items from the loaded game catalog.
- **UT-2** Missing items in the selected game are ignored cleanly (`missing-uniques`).

**Accepted when** clicking the button in PoE 1 or PoE 2 selects only items present in that game's catalog and updates the summary count.

### `log-folder-size-cap`: bound total size of `%LOCALAPPDATA%\PoeRedux\Logs`

**As** a player who uses PoeRedux across many leagues, **I want** old logs pruned by total folder size as well as count, **so that** the `Logs` folder never grows unbounded.

**Rules**
- **LR-1** In addition to keeping the newest 20 `apply`/`restore` logs (`TL-7`), prune oldest logs if total `Logs` size exceeds `25 MB`.
- **LR-2** Always retain at least the newest 5 `apply`/`restore` logs and newest 3 crash logs regardless of size.

**Accepted when** *given* 30 MB of synthetic logs, *when* `RunLog.Start` runs, *then* oldest excess logs are removed while the newest 5 run logs and 3 crash logs remain.

### `render-mode-bilingual-ci`: render Wizard, Basic, and Advanced in EN and VI

**As** a maintainer reviewing UI changes, **I want** `./init.sh --render` to output screenshots of Wizard, Basic, and Advanced in both English and Vietnamese at `1000×540` and `1120×740`, **so that** layout clipping is caught before release.

**Rules**
- **RM-1** `RenderMode.cs` supports `@wizard1`, `@wizard2`, `@basic`, and `@advanced` states with `--lang en|vi`.
- **RM-2** `init.sh --render` produces PNGs for both languages at `1000×540` and `1120×740` in `artifacts/render/`.

**Accepted when** `./init.sh --render` exits `0` and all expected `en` and `vi` PNGs are non-empty.

---

## Part 29: cloud-drive warning, PoE 2 Delirium layers, returning-user wizard skip, and log context

Four features for cloud-sync safety, granular PoE 2 Delirium control, fast startup for returning players, and richer `RunLog` context.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `wizard-skip-returning` | S | `first-setup` |
| **2** | `log-ui-context` | S | `true-log`, `two-languages`, `basic-mode` |
| **3** | `delirium-layer-switches` | S | Nothing |
| **4** | `cloud-drive-backup-warning` | S | `custom-backup-folder` |

### `wizard-skip-returning`: land returning users directly in the workspace

**As** a returning player who already selected a game file, **I want** PoeRedux to open straight into Basic or Advanced mode, **so that** I do not click through the setup wizard on every launch.

**Rules**
- **WS-1** Auto-start on Wizard Step 1 only when no `GamePath` is saved for the active game (`WZ-1`).
- **WS-2** Returning users with a saved `GamePath` (including upgraded `1.2.4` settings) open straight into the workspace, and can still click the header game/path pill to re-open the wizard.

**Accepted when** *given* a `settings.json` with a saved `GamePath`, *when* PoeRedux starts, *then* the workspace opens directly without showing Step 1.

### `log-ui-context`: record UI mode, preset, and language in RunLog

**As** a maintainer reading a `RunLog`, **I want** to see whether the player ran Apply from Basic (and which preset) or Advanced, **so that** I can reproduce their steps accurately.

**Rules**
- **PD-1** Write `UI: <Basic|Advanced>, Preset: <id|none>, Lang: <en|vi>` near the top of every `apply` and `restore` `RunLog`.
- **PD-2** Contains no personal paths or usernames.

**Accepted when** running Apply in Basic (`Balanced`, `vi`) writes `UI: Basic, Preset: balanced, Lang: vi` to the `RunLog`.

### `delirium-layer-switches`: separate Fog and Ash switches for Delirium

**As** a PoE 2 player, **I want** separate switches for the Delirium fog and ash/second layer, **so that** I can keep light atmosphere while removing heavy ash.

**Rules**
- **DL-1** `Delirium` exposes `Fog` and `Ash / Second layer` switches (both on by default when `Delirium` is enabled).
- **DL-2** `SaveSettings` returns null when both are at defaults (`AGENTS.md` invariant).

**Accepted when** toggling off `Ash` in PoE 2 removes only the fog layer and leaves ash files untouched.

### `cloud-drive-backup-warning`: warn when backups or game files sit on OneDrive or network shares

**As** a player whose `LocalAppData` or game folder is synced by OneDrive or a network share, **I want** a clear warning, **so that** file-sync locks do not interrupt Apply or corrupt backups.

**Rules**
- **SG-1** Detect UNC paths (`\\...`) or `OneDrive` segments in the backup root or `GamePath`.
- **SG-2** Show a non-blocking warning in the status/help area recommending a local SSD folder (`custom-backup-folder`).

**Accepted when** *given* a backup path containing `OneDrive`, *when* the app opens, *then* SG-2 is shown without blocking Restore.

---

## Part 30: multi-monitor position, game-check export, partial restore, and shortcuts

Four features for multi-monitor ergonomics, shareable league-day `game-check` summaries, resilient partial restores, and quick mode/language shortcuts.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `window-position-remember` | S | `small-screens` |
| **2** | `game-check-export-report` | S | `game-check` |
| **3** | `restore-retry-locked-files` | M | `patient-files` |
| **4** | `preset-hotkey-switch` | S | `two-languages`, `basic-mode` |

### `window-position-remember`: remember window position and clamp to connected screens

**As** a player with two monitors, **I want** PoeRedux to reopen where I left it—and move back on-screen if I unplug a monitor, **so that** the title bar is never lost off-screen.

**Rules**
- **WP-1** Save `WindowPosition` (`X`, `Y`) alongside `WindowSize` when moved/closed while not minimized or maximized.
- **WP-2** On startup, if the saved rectangle is outside all connected screens' working areas, clamp or center on the primary screen (`small-screens`).

**Accepted when** *given* a saved position on a disconnected monitor, *when* the window opens, *then* its title bar is fully inside the primary screen's working area.

### `game-check-export-report`: export a shareable summary from `scripts/game-check.cs`

**As** a tester checking a new PoE league patch on Windows, **I want** `game-check.cs --out report.md` to write a clean summary without personal paths, **so that** I can paste it straight into an issue.

**Rules**
- **GE-1** Add `--out <path>` to `scripts/game-check.cs` to write a Markdown summary (app version, game, passed/0-match patches, timings).
- **GE-2** Strips local drive/user prefixes from paths in the output.

**Accepted when** running `dotnet run scripts/game-check.cs -- <game> --out artifacts/gc.md` writes a valid summary with no personal paths.

### `restore-retry-locked-files`: resume Restore from remaining files after a file-lock error

**As** a player whose antivirus briefly locked one file during `Restore original`, **I want** the next `Restore` to finish only the remaining files, **so that** already-restored files are not re-processed.

**Rules**
- **RR-1** When `Restore` stops mid-way due to an `IOException` on a locked file, keep the backup entries for files not yet restored and drop only the ones confirmed written back.
- **RR-2** Running `Restore` again puts back only the remaining files and cleans up the backup once empty.

**Accepted when** *given* 10 backed-up files where file #6 is locked on the first Restore, *when* unlocked and Restore runs again, *then* all 10 originals are restored and the backup is deleted.

### `preset-hotkey-switch`: keyboard shortcuts for Basic/Advanced and EN/VI

**As** a keyboard-centric user, **I want** `Ctrl+B` to toggle Basic/Advanced and `Ctrl+Shift+L` to switch EN/VI, **so that** I can switch views without reaching for the mouse.

**Rules**
- **PK-1** `Ctrl+B` toggles `Basic` / `Advanced` when idle and past the setup wizard.
- **PK-2** `Ctrl+Shift+L` toggles `EN` / `VI` anywhere in the window when idle, without interfering with text boxes.

**Accepted when** pressing `Ctrl+Shift+L` switches all visible text between English and Vietnamese immediately.

---

## Part 31: last-applied timestamp, index check, missing-uniques filter, and benchmark compare

Four features for tracking when patches were last applied, diagnosing corrupt game bundles early, cleaning up removed uniques, and catching performance regressions.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `last-applied-timestamp` | S | `backup-per-install` |
| **2** | `verify-game-index-action` | S | `logs-viewer` |
| **3** | `unique-items-missing-filter` | S | `missing-uniques` |
| **4** | `benchmark-compare` | S | Nothing |

### `last-applied-timestamp`: show when the selected install was last patched

**As** a player returning for a new league, **I want** to see when I last ran `Apply` on this install, **so that** I know whether my patches are from this league or months ago.

**Rules**
- **LR-3** Record `LastAppliedUtc` per install in `backup.json` on every successful `Apply` (and clear on `Restore`).
- **LR-4** Display `"Last applied: <date/relative>"` in the Backup details / `…` menu in `EN` and `VI`.

**Accepted when** completing an Apply records `LastAppliedUtc` and displays it across restarts.

### `verify-game-index-action`: read-only game index health check

**As** a player whose `Apply` failed with an Oodle or bundle read error, **I want** a read-only **Verify Game Index** check in Diagnostics, **so that** I can confirm whether my game files themselves are damaged before blaming a patch.

**Rules**
- **CB-4** Reads `_.index.bin` / `Content.ggpk` bundle headers and verifies that every referenced bundle file exists and opens cleanly, without writing any byte.
- **CB-5** Reports `"Game index OK"` or names the missing/unreadable bundle and advises verifying in Steam/Standalone.

**Accepted when** *given* a game folder with one truncated `.bundle.bin`, *when* the check runs, *then* it names that bundle and writes zero bytes.

### `unique-items-missing-filter`: filter and clean up uniques removed by a game update

**As** a player with 80+ selected uniques after a major PoE update, **I want** a **Missing only** filter and **Remove missing** button, **so that** I can clean up removed items in one click.

**Rules**
- **UM-3** When `UniqueItems.Missing.Count > 0`, show a **Missing only** filter chip and a **Remove missing** button in `UniqueItemsView`.
- **UM-4** Clicking **Remove missing** drops only the missing names from settings and updates the summary.

**Accepted when** *given* 2 missing uniques among 50 selected, *when* **Remove missing** is clicked, *then* 48 valid uniques remain and `Missing` is empty.

### `benchmark-compare`: compare Release timings against saved baseline

**As** a developer optimizing `PatchRunner` or `FolderSweepPatch`, **I want** `scripts/benchmark.cs --compare` to diff current timings against the saved baseline, **so that** regressions are obvious.

**Rules**
- **BC-8** `dotnet run -c Release scripts/benchmark.cs -- --compare` reads the baseline saved by `--save-baseline` and prints each step's delta (`%` and `ms`).
- **BC-9** Highlights any step slower by `> 15%`.

**Accepted when** running `--save-baseline` followed by `--compare` outputs a comparison table without errors.

---

## Part 32: dangerous-mod summary, large-backup confirm, spec-link check, and OS language detect

Four features for clearer mod-color summaries, warning before multi-gigabyte backups, keeping `feature_list.json` in sync with specs, and automatic first-run Vietnamese detection.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `first-run-language-detect` | S | `two-languages` |
| **2** | `check-feature-spec-links` | S | Nothing |
| **3** | `color-mods-danger-summary` | S | `two-languages` |
| **4** | `large-backup-confirm` | S | `disk-space-check` |

### `first-run-language-detect`: default to Vietnamese on Vietnamese Windows

**As** a Vietnamese player opening PoeRedux for the first time, **I want** the app to start in Vietnamese automatically if my Windows UI language is Vietnamese, **so that** I can read the setup wizard right away.

**Rules**
- **FL-1** When `settings.json` has no saved `Language`, select `"vi"` if `CultureInfo.CurrentUICulture.TwoLetterISOLanguageName` is `"vi"`, otherwise `"en"`.
- **FL-2** Keep `CultureInfo.CurrentCulture` as `en-US` so numbers, decimals, and game data parsing are never affected.

**Accepted when** *given* no `settings.json` and mocked `CurrentUICulture = vi-VN`, *when* the app starts, *then* the wizard opens in Vietnamese while `1.2` zoom still formats with a dot.

### `check-feature-spec-links`: verify every `feature_list.json` entry in `scripts/check.cs`

**As** a maintainer, **I want** `scripts/check.cs` to verify that every entry in `feature_list.json` points to an existing `spec` file containing its `id`, **so that** specs and tasks never drift apart.

**Rules**
- **CS-1** `scripts/check.cs` checks every feature's `spec` path exists on disk and contains the feature `id` (when `spec` is set).
- **CS-2** Fails with a clear message naming any broken `id` or missing `spec` file.

**Accepted when** `./init.sh` passes with all 168+ features, and fails if a feature's `spec` points to a missing file.

### `color-mods-danger-summary`: show dangerous mod count in the Color Mods summary

**As** a player glancing at the `Color Mods` tile or Basic card, **I want** to see how many `Dangerous` mod lines are active, **so that** I know my danger highlights are on.

**Rules**
- **CG-1** Update `ColorModsViewModel.Summary` to include the `Dangerous` count when `> 0` (e.g. `"94 lines · 67 dangerous"` / `"94 dòng · 67 nguy hiểm"`).
- **CG-2** Falls back to `"94 lines"` if zero `Dangerous` lines are selected.

**Accepted when** selecting 67 dangerous lines and 27 others shows `"94 lines · 67 dangerous"` in EN and `"94 dòng · 67 nguy hiểm"` in VI.

### `large-backup-confirm`: confirm before backing up more than 1 GB of new originals

**As** a player who enabled all `Effects` and `Particles` on `Content.ggpk`, **I want** a confirmation if Apply will copy over 1 GB of new originals, **so that** I am not surprised by disk usage or wait time.

**Rules**
- **BW-1** If newly backed-up originals in the planned `Apply` exceed `1 GB`, ask once before writing: `"This will back up ~{size} of original game files. Continue?"` (`EN` / `VI`).
- **BW-2** Skips the prompt if the originals are already in the backup.

**Accepted when** *given* a mocked Apply planning `1.2 GB` of new originals, *when* Apply is clicked, *then* BW-1 prompts before any file is written.

---

## For every feature here

- Nothing is sent over the network. The only exception is `self-update`, which asks GitHub for releases and downloads them.
- Everything works for `_.index.bin` and `Content.ggpk`, or the app says that it does not.
- A failure at any moment leaves the originals recoverable. Each new step in Apply or Restore gets a crash test.
- Settings and backups from 1.2.4 keep working.
- Messages say what happened and what to do next, in one or two sentences.

## Questions for the owner

1. Do players in your group use both Steam and the standalone client? It does not change the order, but it decides whether to warn users before the fix is out.
2. ~~May the backup format change in a way that older versions cannot read?~~ Not needed: see `backup-per-install`.
3. Is Delete backup used for anything but freeing space?
4. ~~Which patches belong in the `starter-set`?~~ Balanced took its place, and the owner chose its patches on 2026-12-23.
5. In `one-bad-patch`, is it right that the failed patch goes out of the game while the others are applied? The other choice is to stop everything, as today.
6. Have players in your group patched one game while the other was selected? If so, `wrong-game` needs a warning in the release notes too.
7. Does anyone in your group play in a language other than English, or have trouble telling the mod colors apart? Without a yes, `own-language` can wait.
8. Who publishes the next release: this fork, or upstream after a pull request? `safe-release` and `trusted-download` depend on it.
9. ~~Should Effects leave the Delirium fog alone, so that only the Delirium switch removes it?~~ Yes, the owner decided on 2026-12-23.
10. May a developer read the backup list of a real install, without changing it, to check the matches of `recover-originals`?
11. Only if `ground-dangers` is built: should "Show dangerous ground" be on for players who already use Effects? Recommended: they see more after the update, but the ground they could not see can kill them. It would be an exception to EP-9.
12. Who plays the session of `play-check`, and for which game first? Recommended: PoE 2, because the open questions of Parts 14, 16 and 17 are about it.
