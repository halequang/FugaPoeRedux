# Part 12: when writing the game stops half way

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
- **WI-8** If the new index cannot take the old one's place, because another program holds it, the run tries again for 2 seconds. The old index is open again between the tries, and if another program took or changed it, there is no other try. When the run gives up, nothing has changed and it says so. Once the new index is in place the run counts as done, also when it cannot be opened again: its bundles stay.

**Accepted when**
- *Given* a run stopped at any byte of the index, *when* the game is opened, *then* every file has its old bytes or every file has its new ones. For `Content.ggpk`, this holds after Repair.
- *Given* a stopped run, *when* the player restores, *then* all files hold their originals.

**Tried.** With the old index and its bundles put back, Restore gave all 3,000 files their originals. That was `_.index.bin` only.

**Checked** on 2026-12-23, in the source of LibGGPK3 2.7.5.
- The index can be written to another file: LibBundle3 writes all of it anew and flushes once at the end. The swap happens in that flush.
- In `Content.ggpk` the old index alone is not enough. A run also moves the record of the index, and changes folder records, the list of free records and the header. So WI-3 to WI-6 use a journal, not a saved index.

**Built** on 2026-12-23. Tests stop the commit before each write, and mix old and new sectors at random. On a generated game with 84,000 files it took no longer than before.

**Fixed** on 2026-12-26, after a review of all code that writes the game or the backup:
- WI-2: a run that replaced no patched file wrote its new files into the last PoeRedux bundle, which the game was using. Now every run writes new bundles.
- WI-3: when the journal could not be deleted, the end of the finished `Content.ggpk` was cut off. Now the run is done before that, and a journal that stays only makes the app offer a repair that changes nothing.
- WI-7, WI-8: an old bundle that cannot be deleted no longer makes a finished run an error.
- The new originals and the backup list are flushed to the drive before the index changes, and the new index before a Restore deletes the backup. Before, a power cut could leave a patched game without its originals.
- After a save that failed, the backup list always keeps the hash of what the game holds. Before, an unchanged file or a second failure could drop it, and the app then called the game damaged.

**Relation.** `unknown-bytes` is still needed: it also covers damage that has another cause. `apply-preflight` stops a run on a full drive before it starts, and must count the room for the second index.
