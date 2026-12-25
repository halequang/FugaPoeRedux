# Part 8: seeing it, reaching it, and doing it once

Four more gaps, checked on 2026-12-23. "Run" means that the real code or window was run on macOS. No issue asks for these, so how many players they affect is unknown.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Open the app on a small screen | The window is never smaller than 1000x640. A 1366x768 screen at 125% has about 1093x614, less the taskbar, so the bar with Apply may be off the screen. Built | Read; with the limit removed, the window was drawn at 1092x566 and everything could be reached | `small-screens` |
| Choose a patch | Color Mods and Minimap have a preview. The others are described in words only, and the README has one picture, of the window | Read | `patch-pictures` |
| Play both games | Every option is set twice. 17 of the 18 patches are in both games, 11 of them with options | Run | `copy-to-other-game` |
| Use a keyboard or a screen reader | Apply has Ctrl+Enter and focus is visible. But the path field and the three window buttons have no name, and nothing announces the result | Run for the names, read for the rest | `spoken-status` |

| | Feature | Size |
|---|---|---|
| **Built** | `small-screens` | S |
| **Next** | `patch-pictures` | M |
| **Built** | `copy-to-other-game` | M |
| **Later** | `spoken-status` | S |

**Checked, and no gap.** Changed lists of kept folders do get new default folders after an update: only the differences from the defaults are saved.

### `small-screens`: the whole window fits

**As** a player with a small laptop, **I want** to see the whole window, **so that** I can reach Apply.

**Rules**
- **SM-1** The window can be made as small as 1000x540.
- **SM-2** It never opens larger than the free part of the screen, without the taskbar.
- **SM-3** The status bar with Apply is always visible. The tiles and the panel scroll.
- **SM-4** The app remembers the size, and whether it was maximized. If the saved size no longer fits, SM-2 applies.

**Accepted when** *given* 1366x768 at 125% on Windows, *when* the app opens, *then* the title bar and Apply are both visible, also with the list of found installs open.

**Check first.** What Windows does today in this case. It was calculated, not seen.

**Limit.** At 150% that screen is only about 911 wide. This would need another layout, and is not part of this.

**Built** on 2026-12-23, and not yet seen on a small Windows screen. Choices made while building it:
- On a screen with less than 1000x540 free, the window gets as small as the free part, although the layout is not made for it.
- A size is saved only after the user changed it. A window that was made to fit a small screen opens at full size on a larger one.
- The list of found installs scrolls after four lines, so that it cannot push the status bar out.

### `patch-pictures`: see what a patch does

**As** a new player, **I want** to see the game before and after, **so that** I can choose without trying 18 patches one by one.

**Rules**
- **PP-1** The panel of a patch shows two small pictures of the same place: without and with the patch.
- **PP-2** The first are the patches where words help least: Light, Environment, Screen Filters, Delirium, Effects and Particles.
- **PP-3** Each picture is taken with only that patch on, at its defaults, and names the game and the date.
- **PP-4** The pictures come with the app. Nothing is downloaded.
- **PP-5** A patch without pictures looks as it does today.
- **PP-6** All pictures together add at most 3 MB to the exe, which has 23 MB today.

**Accepted when** someone who does not know the app can say, from the pictures alone, what each patch of PP-2 does.

**Needs the owner.** Only someone with the game can take the pictures. They should show no names of other players and no chat.

**Relation.** `plain-notes` improves the words in the same place. The pictures can also go into the README.

### `copy-to-other-game`: set it up once

**As** a player of both games, **I want** to take my choices along, **so that** I do not set everything twice.

**Rules**
- **CG-1** One action: "Copy my choices to PoE 2", or to PoE 1.
- **CG-2** It takes along which patches are on, and the options that mean the same in both games: Camera, Minimap, and the switches of Environment, Light and Screen Filters.
- **CG-3** It leaves out what belongs to one game: the game path, unique items, mod lines, icons, and lists of kept folders. The app says so before it copies.
- **CG-4** It asks first, because it replaces choices, and one click brings the old ones back.
- **CG-5** Patches that the other game does not have are left out.
- **CG-6** It changes settings only. No game file is touched before Apply.

**Accepted when** *given* a zoom of 3.1 and an own list of kept folders in PoE 1, *when* copied, *then* PoE 2 has the zoom, and its own list of kept folders is unchanged.

**Why CG-3.** Loading accepts everything: a unique item that was saved for PoE 1 was also accepted for PoE 2. The app has to choose what fits.

**Relation.** `profiles` would cover part of this. If it is built first, build this on top of it. CG-4 can use `undo-reset`.

**Built** 2026-12-23. Choices made while building it:
- The action is in the menu beside Minimize. "Undo copy" is in the status bar right after it, and in the menu until PoeRedux closes, because a player switches games to see the result.
- Options at their defaults are copied too: they replace what the other game had.
- A patch that only the other game has, such as Atlas Fog, stays on or off as it was there.
- Undo brings back only what the copy replaced. Other choices made since then stay.
- While `find-bad-patch` runs in either game, nothing is copied: it goes by the patches that were on.
- A test fails when a patch with options is neither copied nor left out on purpose.

### `spoken-status`: names and results for screen readers

**As** a player who uses a screen reader or only a keyboard, **I want** to hear what a control is and how Apply ended, **so that** I can use the app without seeing the status bar.

**Rules**
- **SP-1** The path field and the minimize, maximize and close buttons have names.
- **SP-2** The result of Apply and Restore is announced when it appears. The stages in between are not: there are too many.
- **SP-3** The state that the dot shows by color is also in the announced text: "Warning" or "Error" comes first.
- **SP-4** F6 moves between the patches, the panel and the status bar. Today the window has 57 places where Tab stops.
- **SP-5** A test fails when a control that can have focus has no name.

**Accepted when** Narrator on Windows reads the name of every control in the window, and the result of an Apply on a copy.

**Built** on 2026-12-23. Choices made while building it:
- A text block is always called by its text, whatever name it is given. So the status text is hidden from screen readers, and an invisible line next to it holds only the result. During a run it says "Working" once.
- The same result twice is announced twice.
- F6 also goes to the bar of `find-bad-patch` while that is open, and passes over a part where nothing can have the focus. Each part remembers where the focus was. Shift+F6 goes back.
- "All on" also names its column, because there are three.
- SP-5 runs the real window without a screen (`Avalonia.Headless`), for both games, with every panel, what opens from it, and the dialogs.
