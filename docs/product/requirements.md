# Requirements

Features that close gaps in how the app works today: six about backups and runs, and six about [choosing, a new league and leaving](#part-2-choosing-patches-a-new-league-and-leaving). The [roadmap](roadmap.md) starts from what users ask for; this starts from what the app does, checked on 2026-12-22 by running the real code on generated installs or by reading it. Nobody has reported these gaps in the upstream issues that were read, so how often they happen is unknown.

Rules are numbered so that tests can name them. "Install" means one game file: a `Content.ggpk` or an `_.index.bin`.

## Today's process and where it breaks

| Step | What happens today | Gap | How it was found | Feature |
|---|---|---|---|---|
| Choose a file | One backup was kept per game, whatever the file | A second install shared it: originals were lost, patches stacked. Built | Run | `backup-per-install` |
| Choose patches | The row shows the switch, not what is in the game | The user cannot tell what is applied | Read | `applied-state` |
| Apply | It runs to the end | It cannot be stopped, and the window cannot be closed | Read | `cancel-apply` |
| Delete backup | The dialog warns about Restore only | The next Apply takes patched files for originals | Run | `lost-backup-guard` |
| Open the app | A damaged backup list turns Restore off | The originals are still in the archive, but out of reach | Run | `backup-repair` |
| Open the app | Damaged settings are replaced by defaults | The user is not told | Read | `settings-recovery` |

## Order

`backup-per-install` comes first: it is the only gap that loses originals during normal use, and `find-game` would make it more likely by offering several installs. `lost-backup-guard` and `backup-repair` build on its backup format. The other three are independent.

| | Feature | Loses data today | Size |
|---|---|---|---|
| **Now** | `backup-per-install` | Yes | L |
| **Now** | `lost-backup-guard` | Yes, after a warning that does not mention it | M |
| **Next** | `backup-repair` | No, but it looks that way | M |
| **Next** | `applied-state` | No | M |
| **Later** | `cancel-apply` | No | M |
| **Later** | `settings-recovery` | Settings only; a copy is kept | S |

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

### `settings-recovery`: say when settings were lost

**As** a player whose settings file was damaged, **I want** to be told, **so that** I do not apply defaults by mistake.

**Rules**
- **SR-1** If the settings cannot be read, the status bar says: "Your settings could not be read, so the defaults are used. The old file was kept."
- **SR-2** If a saved value is not valid, only that option goes back to its default, as today, and the log names it.
- **SR-3** The notice shows once. It gives way to an error, but not to the replaced-files notice, which waits for it.

**Accepted when**
- *Given* a damaged file, *when* the app opens, *then* SR-1 shows and the copy exists.
- *Given* no file, as on a first start, *when* the app opens, *then* no notice shows.

---

## Part 2: choosing patches, a new league, and leaving

Six more gaps, found on 2026-12-22 by following a player from the first start to uninstalling.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Choose patches | "All on" in EFFECTS also turns on Black Screen, which the app calls "for tests only" | Read | `all-on-safe` |
| Apply | A patch with nothing chosen in it warns "wrong game or outdated PoE Redux" | Run, for Unique Items, Environment and Color Mods | `nothing-chosen` |
| Choose lines and items | Each of the filtered Color Mods lines or unique items is switched one by one | Read | `bulk-select` |
| New league | New mod lines appear in the list uncolored, and nothing points to them | Read; #46 and #57 ask for missing lines | `new-lines` |
| Leave | Deleting the exe leaves the game patched and the backups on disk; the README does not say so | Read | `leave-clean` |
| First start | Every patch is off, with no hint where to begin | Read | `starter-set` |

| | Feature | Size |
|---|---|---|
| **Built** | `all-on-safe` | S |
| **Now** | `nothing-chosen` | S |
| **Next** | `bulk-select` | M |
| **Next** | `leave-clean` | S |
| **Later** | `new-lines` | M |
| **Later** | `starter-set` | S |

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

**As** a new user, **I want** a sensible start, **so that** I see a result before I learn 18 patches.

**Rules**
- **SS-1** Shown only when the user never changed the selection for that game, which the settings already record.
- **SS-2** One line above the patches: "New here? Turn on a starter set", with a list of what it turns on. Nothing is turned on without a click.
- **SS-3** The set leaves out experimental patches, patches that need a choice first, and Effects and Particles until `effect-presets` has a tested Safe choice.
- **SS-4** It goes away after the click, or after any change by hand.

**Accepted when** a new user reaches a first successful Apply with three clicks after the game file is set, checked with someone who has not used the app.

**Open.** Which patches? The owner decides, as the one who plays. Suggested: Camera, Minimap, Color Mods, Environment and Monster Life Bars.

---

## For every feature here

- Nothing is sent over the network.
- Everything works for `_.index.bin` and `Content.ggpk`, or the app says that it does not.
- A failure at any moment leaves the originals recoverable. Each new step in Apply or Restore gets a crash test.
- Settings and backups from 1.2.4 keep working.
- Messages say what happened and what to do next, in one or two sentences.

## Questions for the owner

1. Do players in your group use both Steam and the standalone client? It does not change the order, but it decides whether to warn users before the fix is out.
2. ~~May the backup format change in a way that older versions cannot read?~~ Not needed: see `backup-per-install`.
3. Is Delete backup used for anything but freeing space?
4. Which patches belong in the `starter-set`?
