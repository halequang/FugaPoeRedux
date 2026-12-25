# Part 15: knowing before it matters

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
