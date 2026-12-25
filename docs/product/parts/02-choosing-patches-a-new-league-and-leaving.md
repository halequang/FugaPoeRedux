# Part 2: choosing patches, a new league, and leaving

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

**Built** on 2026-12-23. The list is read when Color Mods is opened, so that is when the marks appear. Read from the real games that day: 456 lines in PoE 1, 68 in PoE 2.

**Limit.** A version of PoeRedux that lists more lines than the one before marks those too, although the game had them.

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
