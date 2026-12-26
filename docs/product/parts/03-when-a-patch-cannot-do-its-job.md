# Part 3: when a patch cannot do its job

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
- **PA-1** A patch can report parts that were on but found nothing. The first are Environment, Light, Screen Filters, Minimap and Monster Icons.
- **PA-2** The result stays a success for what worked and adds one line: "Environment: Fog and Clouds found nothing."
- **PA-3** The patch's panel shows the same at each part until the next Apply or Restore.
- **PA-4** What Monster Icons already notes, such as a removed icon that was replaced by the default one, is shown in its panel and not only in the log.
- **PA-5** Parts that are off are never reported.
- **PA-6** A part that never exists in one of the games is not offered there, so that it does not warn at every Apply.

**Accepted when**
- *Given* a file with rain only and all Environment switches on, *when* applied, *then* the other six are named.
- *Given* the unchanged files of the current version of each game, *when* applied with the defaults, *then* nothing is reported.

**Risk.** False warnings teach people to ignore the real ones. The second case must pass on real files of both games before release.

**Built** 2026-12-23. `PartReport` holds the parts of a run. The switches look at the original of each file, so a part counts as found also when another part or patch changed the same text. Nothing had to be hidden for PA-6: `game-check` found that every switch changes something in both games.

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

### `patch-samples`: what each patch writes, on short samples

**As** a developer, **I want** a test to fail when an edit of a patch goes wrong, **so that** a player is not the first to see it.

**The problem.** No test looked at what most patches write. Life bars was in no test at all, and a wrong edit would have shown only in the game.

**Rules**
- **PS-1** Each kind of edit has a short sample of its file format, and the test compares the whole text: what must change and what must stay.
- **PS-2** On each sample, a second Apply changes nothing and Restore brings back every byte.
- **PS-3** An edit keeps the bytes that it does not mean to change, also in a shader that is not plain ASCII.
- **PS-4** A table, stat description or icon sheet that is damaged, or laid out in another way after a game update, gives an `InvalidDataException` or is read as far as possible. The callers handle no other error.

**Limit.** The samples are made up from the code and its comments. Whether a real file still looks like this is for `game-check`, and what it looks like in the game for `play-check`.

**Built** 2026-12-26 (`PatchSampleTests`, `GameTableTests`). The tests showed four faults, which are fixed: errors of damaged tables that nobody handled, a wrong count of lines and a wrong picture size that stopped the readers, and shaders in which every byte outside ASCII became a question mark.
