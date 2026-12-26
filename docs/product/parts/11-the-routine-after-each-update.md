# Part 11: the routine after each update

Two more gaps, and rules for two features of the roadmap, written on 2026-12-23. "Run" means the app's own code was run on a generated install.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| The player verified the game files on purpose, to get rid of the patches | Each start says "1 patched file was replaced, probably by a game update. Apply again." Only Restore original ends that, and nothing says so | Run | `undone-on-purpose` |
| Apply or Restore is off | With no patch on, the app has no text for why Apply is off. For a missing or wrong file it has one, as the button's tooltip, but a button that is off shows no tooltip | Run for the text and the default of Avalonia; not seen on Windows | `why-off` |

| | Feature | Size |
|---|---|---|
| **Next** | `why-off` | S |
| **Next** | `undone-on-purpose` | S |
| **Built** | `quick-apply` | M |
| **Built** | `profiles` | M |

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

From the [roadmap](../roadmap.md), where #55 is the reason.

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

**Built** on 2026-12-25. `QuickApplyViewModel` runs the window's own Apply (`MainWindowViewModel.ApplySavedAsync`), so the checks are the same. Choices made while building it:
- Only two things ask: a game that may still be patched, and more than 1 GB of new originals. The first shortcut run on a new install can meet the second.
- Cancel and closing the small window stop the run without a question, and wait while the index is saved.
- `--updated`, from the app's own update, still opens the window.
- The window opens with the game it showed last, whatever game a shortcut applied to.
- "Remove PoeRedux's files" leaves the shortcut on the desktop.
- Once the result shows, the small window gives up the lock of `one-window`, so that PoeRedux can be opened beside it.
- A run that failed while it wrote shows its own error, and says to repair the game in PoeRedux when that is needed. "Nothing was applied" is only for a run that did not start.

**Added** on 2026-12-26:
- After a warning or an error the small window has a button "Open PoeRedux". It opens the main window with the game of the shortcut, also when that showed the other game last: the result asks for something in that game. The choices stay as they are in the file.
- A run that a check stopped writes a log too, so that "Copy report" and "Logs" can explain it.
- A screen reader hears "Working" and then the result, as in the main window (SP-2, SP-3).

**Depends on** `one-window` for QA-5. `apply-preflight` makes QA-2 more useful: the game is often still open.

### `profiles`: save, switch and share settings

From the [roadmap](../roadmap.md), where #23 and #43 are the reason. The evidence is thin.

**Built** on 2026-12-24, and not yet tried between two PCs. Choices made while building it:

- A saved profile holds the options of all patches, also of those that are off. Switching back then loses nothing. An option that is not in it goes to its default.
- An exported file holds only the options of the patches that are on. The others would do nothing for the one who gets it.
- The choices of a player with nothing on and no option changed are not kept as "Before the switch".
- Saving under a name that is there replaces that profile, and the button says "Replace" before the click.
- An older version keeps the choices that were used last (PF-9), but deletes the profiles when it saves.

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
