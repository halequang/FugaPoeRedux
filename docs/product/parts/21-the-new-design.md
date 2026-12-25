# Part 21: the new design

Seven features that turn the [design](../../design/ui-ux-design.md) of 2026-12-23 into steps that can be built one by one: English and Vietnamese, a Basic and an Advanced mode, a setup in two steps, and a black and gold look. `two-languages`, `quiet-status` and `quick-presets` are built. Rules such as PR-1 are in the design. They hold here and are not repeated; the rules below add what is needed to build, test and release each step.

**The problem.** A new player sees 17 or 18 patches and an empty path box, all in English. Where new players give up was not measured.

**What it should reach**
1. A new player gets to a first Apply without help.
2. A player who knows the app loses nothing: no choice, no option, no extra click in daily use.
3. Every text is in English or Vietnamese.
4. The app never promises more safety than it has.

**How we know.** The app sends nothing, so nothing is counted. Three players who do not know the app try it on a copy while someone watches, two of them in Vietnamese. Each step is released by itself, so that a problem can be traced to it.

**Not part of it:** new patches, a light theme, a third language, Vietnamese names for mod lines and items (`own-language`), and anything that loads from the internet.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `two-languages` | L | Nothing |
| **2** | `quiet-status` | S | Nothing |
| **3** | `quick-presets` | S | The owner's word on Balanced |
| **4** | `basic-mode` | M | `quick-presets`, `quiet-status` |
| **5** | `first-setup` | M | Nothing |
| **6** | `gold-style` | M | The owner's word on the name |
| **Later** | `max-fps` | S | A look at `effect-presets` in the game, `corpse-boss-revive`, and a number from `speed-check` |

`two-languages` comes first because every later text is then written once, in both languages. It is also the largest: a rough count finds about 350 texts in the code and the views, with the notes, the details, the questions and the reports.

### `two-languages`: English and Vietnamese

**As** a Vietnamese player, **I want** the app in my language, **so that** I understand a warning before I click.

**From the design:** VI-1 to VI-4, the table of states, and "Building it in Avalonia".

**Rules**
- **LG-1** EN and VI are in the header of today's window. A click changes every text at once, also the last result in the status bar. No restart.
- **LG-2** At the first start the language is that of Windows if it is Vietnamese, and otherwise English. After a click, the choice is saved.
- **LG-3** A change during an Apply or Restore never stops or repeats it.
- **LG-4** An error without a known cause gets a translated first sentence, then the English text of the program.
- **LG-5** The language changes only what is shown. Numbers in game files, settings and the log stay as they are today.
- **LG-6** "Copy report" shows its window in the chosen language, but the report itself is in English, because the people who read issues need it.
- **LG-7** A test fails when a text is missing in one language, or when both do not have the same placeholders.

**Accepted when**
- *Given* each state in the design's table, *when* the language changes, *then* no text of the other language is left.
- *Given* the same choices, *when* Apply runs once in each language, *then* the game files are the same, byte for byte.
- A player who speaks Vietnamese has read every text.

**Hard part.** Results and errors are finished English sentences today, some of them made in `PoeRedux.Core`. They must become a key with values first. That step changes nothing the player sees, so do it as a commit of its own.

**Built (2026-12-23).** A text is a `Phrase`: the English words are the key, and the values stay apart from it. `Vietnamese.cs` has the other language. Zoom and other values that the player sets keep the point in both languages, as the box shows them. Texts that only a Debug build draws are not checked by the test.

**Check first.** Whether the trimmed exe can read the language of Windows. `Program.cs` sets English for the whole program, so that the patches write numbers with a point: LG-5 depends on that staying so.

### `quiet-status`: one place for what helps now

**As** a player, **I want** the status bar to offer only what fits the moment, **so that** I see the right button and do not delete my backup by mistake.

**From the design:** MN-1 to MN-5 and ST-5 to ST-8.

**Rules**
- **QS-1** It is built in the window of today, before Basic, so that both modes get the same status bar.
- **QS-2** Every action that the status bar has today stays reachable by mouse and keyboard. None is lost in the move.
- **QS-3** Delete the backup asks first, as today, and is never the item that has the focus when the menu opens.
- **QS-4** After an error, Copy report shows in the place of ST-5, not only in the menu.

**Accepted when**
- *Given* each state in the design's table, *then* the buttons are the ones in brackets there, and only of one kind.
- *Given* a patched game and nothing that waits, *then* Apply is quiet, still works, and "Problem in the game?" shows.
- *Given* 1000 by 540 in Vietnamese and the longest text, *then* no button is cut off.

**Relation.** It moves the buttons of `backup-check`, `leave-clean`, `problem-report` and `undone-on-purpose`. Their rules stay.

### `quick-presets`: a good start with one click

**As** a new player, **I want** a sensible set of patches, **so that** I see a result before I learn each one.

**From the design:** PR-1 to PR-7, with Balanced, Info Only and Custom.

**Rules**
- **QP-1** The choice that Custom brings back is saved for each game, so that it is still there after a restart.
- **QP-2** A second preset does not replace that choice: Balanced, then Info Only, then Custom gives the player's own patches.
- **QP-3** If a patch of a preset does not exist for the game, it is left out, and the preset still shows as active.
- **QP-4** Until `basic-mode` is built, the presets are in one row above the patches.
- **QP-5** A preset is a change like any other: the rows show what is not applied yet (`applied-state`). While `find-bad-patch` runs, the presets are off, as all choices are.
- **QP-6** An older version that reads the settings finds the patches that were on last.

**Accepted when**
- *Given* own patches, zoom and colors, *when* Balanced, Info Only and Custom are clicked, *then* the choices and options are the same as before.
- *Given* Balanced, *when* one patch is turned off by hand, *then* Custom is marked.

**Built (2026-12-23).** The set for Custom is the one that was on when a preset was clicked. With no patch on there is nothing to bring back, so Custom stays off. When the status bar shows something that the player has to act on, a preset does not replace it, and Undo is not offered then.

**Relation.** This takes the place of `starter-set`, which is closed. The choices Clean, Safe and Custom of `effect-presets` are for one patch; these are for all patches. Both say "Custom". If players confuse them, this one gets another name.

### `basic-mode`: four cards instead of 18 patches

**As** a player who wants a clearer game, **I want** to see only what most people need, **so that** I am done in a minute.

**From the design:** MO-1 to MO-10, AD-1 to AD-6, FD-1 to FD-3 and SZ-1.

**Rules**
- **BM-1** The names in the line of MO-2 are links: a click opens Advanced with that patch selected.
- **BM-2** Every control in Basic uses the same choice as its row in Advanced. There is no second copy that could differ.
- **BM-3** "Show all" turns off all ten patches of MO-3. If patches other than Shadows and Delirium go off with it, the status bar names how many and offers Undo.
- **BM-4** The number of patches in "Advanced: all 17 patches" comes from the catalog of the chosen game.
- **BM-5** The status bar and the menu are those of `quiet-status`, the same in both modes.
- **BM-6** What needs Advanced, such as a warning about a kept folder, says so in Basic with a link.

**Accepted when**
- *Given* Black Screen on in Advanced, *when* Basic opens, *then* it is named there as a warning.
- *Given* settings from 1.2.4, *when* the new version opens, *then* it is in Advanced with the same choices.
- *Given* a change of mode and back, *then* the saved settings differ only in the mode.
- *Given* 1000 by 540 in Vietnamese, *then* every control in Basic can be reached.

**Built (2026-12-23).** `MainWindowViewModel.Basic.cs` holds no choice of its own: it shows the rows of Advanced. Choices made while building it:
- Shadows or Delirium alone is the level Custom, so the line of MO-2 then names it. With the level Clearer it does not, because the card shows both.
- The names of BM-1 and the warnings of BM-6 are two lines. BM-6 covers folders, lines and unique items that are gone, a patch with nothing chosen, and what Effects and Particles say about each other.
- Undo after a level is that of the presets. As there, it is not offered when the status bar shows something that the player has to act on.
- The presets stay in one row above the cards. Their summaries came with `preset-summary`.
- The switch between the modes is hidden during the setup, where a click would change nothing that can be seen.
- The slider and the sketch follow `zoom-preview`, except ZP-5, which needs `zoom-limit`. Nobody has compared the sketch with the game yet, so that feature stays `unverified`.

### `first-setup`: the game, then its file

**As** a new player, **I want** to be led to my game file, **so that** I do not have to know what `_.index.bin` is.

**From the design:** WZ-1 to WZ-6 and HD-1 to HD-4.

**Rules**
- **SW-1** A saved file that is gone, such as on an unplugged drive, does not open the setup: the player's choices stay in view, and the search of `find-game` runs as today. The setup opens only for a game that never had a file.
- **SW-2** "Look around first" closes the setup without a file. Apply stays off, and the status bar says why.
- **SW-3** Step 2 says which file to look for: `Content.ggpk` for the standalone client, `Bundles2\_.index.bin` for Steam and Epic.
- **SW-4** "Change" beside the path opens step 2 for the chosen game. Escape and Back leave everything as it was.
- **SW-5** The setup writes nothing into the game, and Apply never starts by itself.

**Accepted when**
- *Given* one Steam install and no settings, *when* the app starts, *then* two clicks lead to the patches with the right file.
- *Given* settings from 1.2.4 with a file, *when* the app starts, *then* there is no setup.
- *Given* the other game's file in step 2, *then* one click switches to that game and keeps the file.

**Built** on 2026-12-23, tested with made-up launcher files only. Where it says more than the rules:

- WZ-1: settings that could not be read do not tell whether the game had a file. The setup stays closed then, and the search of `find-game` fills the file in as before, because a choice in the setup would replace those settings (SC-5 of `save-choices`).
- WZ-2: this takes the place of FG-4 and FG-5 for a game that never had a file. Both stay as they were for a file that is gone.
- WZ-4: the file is opened for reading to see which game it is from. "Switch to PoE 2" closes the setup with that file, and the first game keeps its own.
- SW-2: a game that the player only looks around in does not open the setup again until the next start.
- HD-4: the launcher shows only after a search found the file since the start. The app does not search when the saved file works (FG-1).

### `gold-style`: the look of FunGaming VN

**As** the owner, **I want** the app to look like our site, **so that** players know who made this version.

**From the design:** SY-1 to SY-4, AC-1, AC-2 and the header.

**Rules**
- **GS-1** All colors come from `App.axaml`. No view has its own.
- **GS-2** A test computes the contrast of each pair of text and ground, and fails below 4.5 to 1. A gold button must hold this over its whole width: the gradient of the first draft ended in `#A16207`, which has 4.1 with black text.
- **GS-3** Fonts are in the exe or come from Windows. Nothing is loaded from the internet.
- **GS-4** If the app carries the name FunGaming VN, it says "Based on PoeRedux by Gineticus", and the MIT license with its copyright notice comes with it.
- **GS-5** The name of the exe, the settings folder and the backup folder stay `PoeRedux`. Otherwise players lose their backups, and `self-update` stops working.

**Accepted when** all states are drawn in both languages at 1100 by 720 and 1000 by 540, and the owner has looked at them on Windows.

**Check first.** How much the fonts add to the exe of 23 MB. Without a clear gain, Segoe UI stays.

**Built on 2026-12-24.** How it differs from the plan:
- No font was added: Segoe UI and Consolas have the Vietnamese letters, and the exe stays at 23.6 MB.
- The credit and the license are in "About PoeRedux…" in the menu. The mark's tooltip has the credit too.
- In a window narrower than 1100 with a button for an update, only the mark shows, without the name. Otherwise the path of the game file would be cut to a few letters (HD-2).
- The button that says yes in a question is orange. Red is only for what went wrong.
- The icon of the exe is still the one of the original project.

### `max-fps`: hide more, knowing what it costs

**As** a player with a slow PC, **I want** one click for the most frames, **so that** I do not choose among effects I do not know.

**Rules**
- **MF-1** It is Balanced with Environment, Light, Screen Filters, Loading Screen, and the Safe choice of `effect-presets` for Effects and Particles. Corpses joins only after `corpse-boss-revive`.
- **MF-2** Before the first use it says what may be missed, in one sentence with real examples.
- **MF-3** The name promises frames only if a measurement on a real PC showed them. Otherwise it gets another name.
- **MF-4** The dangers named in EP-6 stay visible in both games.

**Accepted when** the owner has played a boss and a map in each game with it, and nothing from EP-6 was hidden.

### Decisions for this part

1. **The name.** May the app carry the name and mark of FunGaming VN? Recommended: yes, with GS-4.
2. **Balanced.** Are Camera, Minimap, Color Mods, Monster Icons, Shadows and Delirium right? The owner plays, so the owner decides.
3. **Who reads the Vietnamese texts** before a release?
