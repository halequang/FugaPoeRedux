# Part 1: backups and runs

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
- The same guard works when an archive was deleted by hand. Restore then puts back what it can, and the rest stays listed. Deleting the whole backup folder is noticed by the mark in the game since `patched-elsewhere`.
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

**Fixed** on 2026-12-26, after a review of all code that writes the game or the backup:
- With a damaged list and an archive that does not open, files of that archive were in no list, and passed for originals. Now every file that the game loads from PoeRedux's bundles and that nobody knows counts as patched without a backup (CO-4). This can include originals that an earlier Restore put back: the app cannot tell, so it asks to verify the game files.
- A rebuilt list that does not name its game file was given to any install, whose Restore then deleted it. Now that game must hold bytes that are not the original in a bundle of PoeRedux. If no game does, the backup is kept and not used.
- Without a previous list, a damaged one counted as damaged only once. Now the renamed file says so at each start until a new list is saved.
- An archive whose list could not be saved is deleted. One that a power cut left without a list is not used for a game that is marked as restored.
- Files that PoeRedux added are known by their place, also when a rebuilt list lacks them.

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
