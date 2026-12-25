# Part 10: originals that can be trusted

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
