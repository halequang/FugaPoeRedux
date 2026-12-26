# Part 4: around the game file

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

### `ends-when-closed`: a closed PoeRedux is gone

**As** a player who closed PoeRedux, **I want** it to be gone, **so that** I can open it again.

**The problem.** Three times on 2026-12-25 the window closed and the process stayed, once for minutes. It holds the lock of `one-window`, so a new start may only say that PoeRedux does not answer. The cause is not known: it did not come back in 1,666 rounds on GitHub.

**Rules**
- **EW-1** A process that is still there 10 seconds after its window was closed ends itself, whatever holds it, with the exit code it would have had.
- **EW-2** Never while a run still changes files.
- **EW-3** Before that it writes a log: how far the end came, its threads and the names of the loaded files, without folders. If the log takes more than 5 seconds, the process ends without it.
- **EW-4** After the player removed PoeRedux's files there is no log.
- **EW-5** The log is not in the Logs window, and a problem report includes it when it is newer than the last run.
- **EW-6** The tests of the release exe fail if it happens there.

**Limit.** This hides the fault, it does not repair it. If Windows already took down the other threads, nothing in the process can act any more.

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

### `kept-choices`: every choice comes back

**As** a player who chose colors, icons and folders, **I want** them back at the next start, **so that** I do not choose them twice.

**The problem.** Only some options of some patches were tested. A patch that saves an option wrongly loses it without a word.

**Rules**
- **KC-1** Every option of every patch with options comes back from the settings file as it was, alone and together with others, also into a patch that had other choices. Nothing of it is named as invalid.
- **KC-2** Options at their defaults are not saved, and Reset brings back all of them.
- **KC-3** The older format of Monster Icons, with one icon for all monsters, is still read. An icon in the new format wins.

A new patch with options fails these tests until they know its options.

### `shop-folders`: Microtransactions empties the shop and nothing else

**As** a player who hides shop effects, **I want** portals, waypoints and map devices to stay, **so that** I still see what I click on.

**The problem.** The walk through the folders was tested for Effects and Particles, and hardly for Microtransactions.

**Rules**
- **MW-1** It empties the four types of effect files under `metadata/effects/microtransactions`, at any depth, and no file of another type or place.
- **MW-2** Portals, waypoints and map devices stay, matched by the start of the path.
- **MW-3** The player's own list decides: a kept folder or single file stays, a built-in one that was taken off is emptied, and a later change of the list takes effect at the next Apply.
- **MW-4** With Effects and Particles on too, a kept shop folder stays.

**Limit.** The install is a generated one. How the effects look in the game is a round of `play-check.md`.

### `start-release`: start the exe that players get

**As** the owner, **I want** the release exe to be started before a release, **so that** a player is not the first to do it.

**The problem.** The tests run the Debug build. The release exe is trimmed, and what trimming broke shows only when it runs. Until now it was only built.

**Rules**
- **SX-1** On every push, the exe is built by the script of a release (`release-rehearsal`) and opened five times. Each time its window shows, and the process ends within 15 seconds after the window was closed, without a crash log.
- **SX-2** A second start ends by itself and leaves the first one open.
- **SX-3** Damaged settings do not stop it, and a copy of them is kept.
- **SX-4** With `--apply`, it patches a generated game with the real Oodle, as `_.index.bin` and as `Content.ggpk`. The log names the version and says how it ended.
- **SX-5** This runs only on GitHub, and only where no PoeRedux folder is: the exe always uses the real `%LOCALAPPDATA%\PoeRedux`.
- **SX-6** A release stops if any of it fails.

**Limit.** Nobody looks at the window, and the game is a generated one.

### `clicked-window`: use the window of that exe

**As** the owner, **I want** the main buttons of the release exe clicked on every push, **so that** I do not have to repeat it by hand for each release.

**The problem.** The tests call what is behind the buttons, or use a window without a screen in the Debug build. Whether a click works in the exe that players get was only tried by hand.

**Rules**
- **UC-1** Switch a patch on, click Apply, then Restore original: the game file is patched, and then has its old bytes.
- **UC-2** A choice survives when the process is ended 3 seconds later, and the next start shows it.
- **UC-3** Reset puts the default in the settings, and Undo reset brings the old value back.
- **UC-4** The language changes in the open window, in both directions.
- **UC-5** The controls are found by the names that a screen reader reads. A click that finds none fails and lists what is there.

**Limit.** As for `start-release`. A name that is found can still be drawn wrong, so `windows-check.md` stays.
