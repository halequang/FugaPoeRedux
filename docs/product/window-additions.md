# Small helpers for the new window

Eight small features, seven written on 2026-12-23 and one on the day after, for moments that the [design](../design/ui-ux-design.md) leaves to the player: waiting for a long Apply, starting the game, bringing a list of items along. What is built says so in its section. The design itself has its features already: [Part 21](parts/21-the-new-design.md), [redesign-additions.md](redesign-additions.md) and [logs-and-crashes.md](logs-and-crashes.md).

They come from 48 ideas that another tool wrote on these days. The others are built, planned already, or left out: see the end. `read-only-file-guard` was built that day. No player has asked for these eight, so none of them goes before the design.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `see-progress` | S | Nothing |
| **2** | `paste-uniques` | S | Nothing |
| **3** | `report-graphics` | S | A real settings file of each game |
| **4** | `known-installs` | S | `first-setup` |
| **5** | `check-now` | S | `quiet-status` |
| **6** | `last-backup-check` | S | `quiet-status` |
| **7** | `start-game` | S | `quiet-status` |
| **8** | `window-position-remember` | S | `small-screens` |

A warning for dark mod colors is one more rule for `clear-colors`, below. Every new text is in English and Vietnamese (`two-languages`).

### `see-progress`: progress on the taskbar

**As** a player who does something else during an Apply, **I want** to see on the taskbar how far it is, **so that** I do not have to look into the window.

**Rules**
- **TK-1** While files are checked, written, restored or downloaded, the button on the taskbar shows the same progress as the status bar.
- **TK-2** When the run ends and the window is not in front, the button flashes until the player opens the window. After an error it is red until then. It flashes in the same way when a run stops to ask something, such as before a large backup.
- **TK-3** If Windows refuses, nothing is shown and the run goes on. It never causes an error.
- **TK-4** No sound, and no message outside the window.

**Accepted when**
- *Given* a minimized window, *when* an Apply runs on a copy, *then* the button fills, and flashes at the end.

**Built** on 2026-12-24, in `Taskbar.cs`. The button shows whole percents. A question that PoeRedux asks counts as its window: answering it ends the flashing. Whether the window is in front is what Windows says: Avalonia also calls a question active that opened behind another program (seen on Windows 11 on 2026-12-25). The small window of `quick-apply` has the same on its own button, and is red also when nothing was applied because of a check or a question. Nobody has seen it on a real taskbar yet.
- *Given* the window in front, *then* nothing flashes.

**Check first.** Avalonia seems to have nothing for this, so it needs Windows' own `ITaskbarList3` and `FlashWindowEx`. Check it in the trimmed exe (`./init.sh --publish`), because Debug does not show such faults.

### `paste-uniques`: bring a list of uniques

**As** a player who follows a guide, **I want** to paste its list of uniques, **so that** I do not search for thirty items one by one.

**Rules**
- **UL-1** Unique Items gets "Paste list". It reads the clipboard only on this click: one name on each line, or names between commas.
- **UL-2** The whole name must match. Capitals, spaces around it and the kind of apostrophe do not matter. A name that contains a comma is tried as a whole first.
- **UL-3** Items that were on stay on. The result is told in the panel: "18 turned on, 3 were on already, 2 not found: …". Names that were not found are not saved.
- **UL-4** One click takes it back, with the undo of `bulk-select`.
- **UL-5** "Copy list" copies the names that are on, one on each line. Pasting that list turns on the same items.
- **UL-6** Without a loaded list of items, both are off and say why. More than 1 MB of text is refused.

**Accepted when**
- *Given* three right names and a wrong one, *then* three are on, the wrong one is named, and undo brings back the choice from before.
- *Given* any choice, *when* it is copied, reset and pasted, *then* it is the same.

**Built** 2026-12-24. `NameList` in Core finds the names, and `UniqueItemsViewModel.Paste` turns them on. A selected unique that the game no longer has is copied too, but a paste after Reset does not find it: it is named as not found. The panel names the first five that were not found, each cut after 40 characters.

**Relation.** `profiles` takes along every choice of a game. This takes only names, in a form that people can write in a chat.

### `report-graphics`: the graphics setting in the report

**As** someone who reads reports, **I want** to know the renderer and the graphics card, **so that** I do not have to ask after a crash.

**Rules**
- **RP-7** "Copy report" names the renderer that the game is set to: DirectX 11, DirectX 12 or Vulkan. If it cannot be read, it says "not known".
- **RP-8** From the settings file of the game only that one line is used. Nothing else of it reaches the report or the log, because the file may hold data about the account.
- **RP-9** It names the graphics card and the free space on the drive of the game, without the drive's name.
- **RP-10** The file is only read, only when a report is made, and may be missing.

**Accepted when**
- *Given* a settings file with made-up account lines, *then* none of them is in the report or the log.
- *Given* no file, *then* the report is made as today.

**Check first.** Players in the game's forum name `production_Config.ini` (PoE 1) and `poe2_production_Config.ini` (PoE 2), in Documents under My Games, with the line `renderer_type`. Compare that with a real file of each game before building.

**Built** 2026-12-25 (`GameGraphics`). Both file names were found on a real PC. The PoE 2 file has `renderer_type=DirectX12`; the PoE 1 file there has no such line, so its report says "not known". The values `DirectX11` and `Vulkan`, and the line in PoE 1, are still to be compared with a real file. Only the three known names are ever written, so a strange value cannot carry anything else into the report.

**Relation.** Goes on with the rules of `problem-report`. `named-file` tells the player what an error means; this helps the person who reads it.

### `known-installs`: which install is patched already

**As** a player with two installs of a game, **I want** to see which one has the patches, **so that** I choose the right one.

**Rules**
- **SW-6** In step 2 of the setup, an install with a backup says "Patched with PoeRedux" / "Đã vá bằng PoeRedux".
- **SW-7** An install without a backup says nothing. "Not patched" would be a guess: another tool, or PoeRedux on another PC, may have changed it.
- **SW-8** It is told from the backup list alone. No game file is opened, and the list of installs does not wait for it.

**Accepted when** *given* two installs, one with a backup, *then* only that one has the mark, also after its patches were restored and applied again.

**Check first.** After a Restore a backup can still exist. The mark needs files that are patched, not just a backup.

**Built** 2026-12-24. `BackupStore.PatchedAmong` reads the backup lists after the installs are shown. A backup without a patched file gives no mark, and one that cannot be read says nothing about its install. The mark also shows with "Change", which opens the same step.

### `check-now`: look for a new version now

**As** a player whose game was just updated, **I want** to look for a new PoeRedux, **so that** I do not have to restart the app.

**Rules**
- **CU-1** The menu "…" gets "Check for a new version". It asks the same place as the check at the start.
- **CU-2** The status bar says "This is the newest version, 1.2.5", shows the update button, or says that GitHub could not be reached. The check at the start stays silent, as today.
- **CU-3** It is off during a run and while a check is going on.

**Built** on 2026-12-24. Different from the plan: when there is no answer, the text says that GitHub did not say if there is a new version, because that is also so without a network, without any release, and with a release that has no version in its name. The question about replaced files stays with its buttons, and the answer stands before it. An answer that comes after a run has started does not cover the result; a new version then still gets its button at the top.

**Accepted when** each of the three answers was seen with a made-up reply, and the check at the start still says nothing without a network.

### `last-backup-check`: when the backup was last good

**As** a player before a new league, **I want** to see when my backup was last checked, **so that** I know whether to check again.

**Rules**
- **BC-8** When every original was good, the date is kept for that install. The menu shows "Check backup, last good on 23 Dec".
- **BC-9** A check that was stopped, or found something missing, damaged or without a hash, removes the date.
- **BC-10** An Apply that adds originals removes it too, because those were not checked.
- **BC-11** A date that is not there is shown as nothing, not as a warning.

**Accepted when** *given* a good check, *then* the date is there after a restart, and gone after an Apply that adds an original. Version 1.2.4 still opens the backup.

**Built** 2026-12-24. The date is in the settings (`LastBackupCheck`), so nothing in the backup changes. With it are the size and the time of each archive that was checked. It shows only while the originals that are needed now are all in those archives, so BC-10 also holds for a backup that was made anew or copied over. The menu says "Check the backup, last good on 23 Dec 2026", with the year.

### `start-game`: start the game from here

**As** a player who has just applied, **I want** to start the game with one click, **so that** I see the result.

**Rules**
- **LN-1** After an Apply or Restore that worked, and nothing else is offered there, the status bar offers "Start PoE 2" / "Mở PoE 2". It never comes after an error.
- **LN-2** For Steam it asks Steam to start the game, 238960 for PoE 1 and 2694490 for PoE 2. For another launcher the button is not shown until its way was tried on a real install.
- **LN-3** It never starts the game by itself, and gives the game no options.
- **LN-4** During `find-bad-patch`, where the player starts the game at each step, it is offered as well.

**Accepted when** the owner has started both games with it from Steam, and an install of another launcher shows no button.

**Relation.** "Problem in the game?" keeps its place (ST-5). If both do not fit in Vietnamese at 1000 by 540, this one goes into the menu.

**Built** on 2026-12-24. Still open: the owner starts both games with it. Choices made while building it:
- Both fit, so the button is in the status bar, to the right of "Problem in the game?".
- An install counts as Steam's when Steam's own file for the game (`appmanifest_238960.acf`) lies in the library and names this folder. A copy of the game beside it gets no button, because Steam would start the other one.
- An Apply with a warning offers it too, when at least one patch came into the game. A Restore that left files to verify does not.
- In the search for a bad patch it is in the panel, before the answers.

### `window-position-remember`: open where the window was

**As** a player with two monitors, **I want** the app to open where I left it, **so that** I do not move it off the game each time.

**Rules**
- **WP-1** The place of the window is saved with its size, and only when the player moved it. A maximized window opens maximized on the same screen.
- **WP-2** If the title bar would not be on a screen that is connected now, the window opens in the middle of the main screen, as today.
- **WP-3** The size is made to fit the screen that the window opens on, with the scaling of that screen (`small-screens`).
- **WP-4** An older version still reads the settings, and a place that is not valid is ignored.

**Accepted when** *given* a place on a monitor that is gone, *then* the whole title bar is on the main screen. *Given* two monitors with 100 and 150 percent, *then* the window opens on the one where it was closed.

**Built** on 2026-12-24. Still open: two monitors with different scaling on a real Windows PC. Choices made while building it:
- A title bar that is partly off a screen moves in, until all of it shows. The bottom of the window may stay below the screen.
- A place on a monitor that is gone stays saved until the player moves the window, so it counts again when the monitor is back.
- That is also so when the monitor goes while the app is open: a move that comes with a change of the screens is from Windows, not from the player.
- A window closed while minimized opens as it was before: maximized or not, on the same screen.
- When Windows still counts the window to another screen right after it opened, the app places it once more, with the scaling of the right screen.
- The place has its own name in the settings, `windowPlace`. Older versions read the size as before.

## One more rule for `clear-colors`

- **CC-6** When the player picks a color with a contrast below 3 to 1 on black, the panel says that it is hard to read. It does not forbid it. The standard colors, with 4.1 at the lowest, give no warning.

CC-4 compares colors with each other only, so a dark grey for Dangerous gives no word today.

## Left out

Of the ideas in Parts 30 to 32 of [requirements.md](requirements.md), three were left out here at first and are built: `last-applied-timestamp`, `large-backup-confirm` and `first-run-language-detect`, which is LG-2 of `two-languages`. `color-mods-danger-summary` is built too. The owner left out the other six on 2026-12-25.

| Idea | Why |
|---|---|
| A color set for color-blind players, moving all shown lines to a group, Steam libraries and Epic folders on other drives, checksums for a release, help with SmartScreen, `oo2core.dll` | Built, or in the README |
| Apply from a shortcut | `quick-apply` |
| Settings as a file | `profiles` |
| Skipping a version, what changed in a version | `update-notes` |
| A question when closing with changes that are not applied | The choices are saved, and the rows say what waits (`applied-state`). A question at each close is in the way |
| Keeping the bodies of rare monsters and bosses | After `corpse-boss-revive`, if a player asks |
| A warning that `Content.ggpk` grows | Nobody has measured that it is a problem |
| Pictures of every window in both languages, a start without the setup for players who have a file, a limit for the logs | Built, or a rule of `first-setup`, or not needed: the newest 20 logs of runs are kept |
| A button for the uniques of bosses | Somebody would have to keep the list right in each league. `paste-uniques` does it |
| The mode and the preset in the log | After `basic-mode` |
| A warning about OneDrive and network drives | Try first whether they cause a fault |
| Fog and ash of Delirium apart, reset of all patches, marks on kept folders, color themes for the minimap, quick choices for monster icons, time left | Nobody has asked. A time that jumps is worse than none |
| Vietnamese on a Vietnamese Windows, a button that removes missing uniques, timings beside the saved baseline | Built: LG-2, "Remove missing", and `scripts/benchmark.cs` |
| Going on with a Restore that stopped at a locked file | There is no half Restore: the index changes in one step at the end. A stopped one is run again from its start |
| A report file from `scripts/game-check.cs` | It prints one already, without a path of the PC. `> report.txt` saves it |
| A check of the game's index | Apply says when a file is missing or damaged. Only the launcher can check and mend all of them |
| Keys for Basic, Advanced and the language | Nobody has asked. The keyboard reaches the switches |

## Decisions for the owner

1. **Which first?** `see-progress` and `paste-uniques` are built.
