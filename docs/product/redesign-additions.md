# What the second prototype adds

On 2026-12-23 at 18:23 the prototype in `artifacts/ui-ux-prototype.html` was redesigned. It was run in a browser and compared with the approved [design](../design/ui-ux-design.md). Most of it has a feature already: [Part 21](parts/21-the-new-design.md) and [logs-and-crashes.md](logs-and-crashes.md). This file has only the rest. `preset-summary` and `zoom-preview` are built.

## What to do with each new part

| New in the prototype | Decision |
|---|---|
| Zoom slider and a small picture | New: `zoom-preview` |
| Bars for "Clarity" and "FPS" on each preset | New, in another form: `preset-summary` |
| Search and All / Enabled / Disabled above the patches | New: `patch-filter` |
| New colors, pixel gamepad as the mark | `gold-style` |
| Tags on the game cards, such as "Full Minimap" | `first-setup`, without "FPS Boost" |
| Progress line in the status bar | The app has one. `cancel-apply` adds Cancel |
| Messages that pop up and vanish after 3 seconds | Left out: a player who looks at the game misses them, and results already stay in the status bar (`full-result`). The Copy button of the report already says "Copied" |
| "Game status: Ready" on every patch | Left out: it always says Ready. `applied-state` says what is really in the game |
| Three tabs for logs and crashes | Decided already: `named-file`, `recent-logs`, `game-log` |

**Do not take over.** The redesign was made from the first draft, so these faults are back:
- "Boss skills and dangerous ground stay visible", and "danger & boss mechanics kept visible" on Effects and Particles. That is not true: #71.
- Max FPS as a preset, and promises of more frames. No patch was measured, and MS-6 says that the app shows no numbers.
- A preset changes the zoom and does not bring the player's own choice back.
- PoE 1 and PoE 2 are no longer one click apart.
- The switches cannot be reached by keyboard: 0 of 23.
- The cards are cut off without scrolling when the window is low.

| | Feature | Size | Needs first |
|---|---|---|---|
| **With `quick-presets`** | `preset-summary` | S | `quick-presets` |
| **With `basic-mode`** | `zoom-preview` | S | One look in each game |
| **Later** | `patch-filter` | S | Someone who misses it |

### `preset-summary`: what a preset does, in facts

**As** a new player, **I want** to compare the presets at a glance, **so that** I choose without reading about every patch.

**The problem.** The bars show 82% clarity and 74% FPS for Balanced. The numbers are typed into the page. Nobody measured them, and they would differ on every PC. Custom always shows 50 and 50, whatever is on.

**Rules**
- **PB-1** Each preset has two short lines in place of the bars: what it shows and what it hides.

| Preset | English | Vietnamese |
|---|---|---|
| Balanced | Shows: camera, map, mod colors, icons · Hides: shadows, Delirium fog | Hiện: camera, bản đồ, màu mod, biểu tượng · Ẩn: bóng đổ, sương Delirium |
| Info Only | Shows: camera, map, mod colors, icons · Hides: nothing | Hiện: camera, bản đồ, màu mod, biểu tượng · Ẩn: không có gì |
| Custom | 7 patches on, 3 hide something | Đang bật 7 mục, 3 mục có ẩn bớt |

- **PB-2** The lines are made from the patches of the preset, not typed in. If the list changes, they change too.
- **PB-3** Custom counts the choice it would bring back. Without one, it says "Your own choice".
- **PB-4** A preset with a patch that may hide dangers says so on its card.
- **PB-5** No bar, percentage or word about speed.

**Accepted when**
- *Given* a patch that is added to Balanced in the code, *then* its card names it without another change.
- *Given* each preset in Vietnamese at 1000 by 540, *then* both lines can be read.

**Built** 2026-12-23. `PresetCard` makes the lines; a new patch needs its word there, and a test fails without one. "May hide dangers" is shown for Particles, Effects and Corpses (#71, #74), also on Custom, where it has the second line. The text of Custom is shorter than first written, so that it fits at 1000 by 540.

**Relation.** If `speed-check` measures a clear gain, the README says it (MS-5), not the card.

### `zoom-preview`: see what a zoom means

**As** a player, **I want** to see what 1.8 or 2.4 does, **so that** I do not apply and start the game for each try.

**The problem.** In the prototype the frame gets **smaller** when the zoom goes up. That looks as if the player sees less, but a higher number shows more. The slider also ends at 2.4, while the app allows 10: moving it would lower a zoom of 3.0 that was set in Advanced.

**Rules**
- **ZP-1** The frame is the screen and stays the same size. When the zoom goes up, the character and the ground in it get smaller, and more ground shows.
- **ZP-2** It is a drawing, not a promise: below it stands "Sketch" / "Hình minh họa". It has no monsters with made-up distances.
- **ZP-3** The slider goes from 1.2 to 3.0 in steps of 0.1. The five buttons stay.
- **ZP-4** A higher zoom that is already set shows as a number beside the slider, and the slider stands at its end. The value changes only when the player moves it.
- **ZP-5** Above the limit of `zoom-limit`, the warning of ZL-2 shows here too.
- **ZP-6** Moving the slider turns Camera on, as the buttons do. It is saved once, when the player stops (`save-choices`).
- **ZP-7** The slider works with the arrow keys and has a name. The drawing is not read aloud.

**Accepted when**
- *Given* a zoom of 5.0 from Advanced, *when* Basic is opened and closed, *then* the zoom is still 5.0.
- *Given* 1.2 and 2.4, *then* the drawing at 2.4 shows more ground.

**Check first.** Whether twice the number shows twice as far. One screenshot at 1.2 and one at 2.4 from the same place, in each game. Until then the drawing only says "more" and "less".

**Built** 2026-12-24, the slider and the sketch of Basic with `basic-mode`, and the same sketch in the panel of Camera. Above 4.0 the sketch stays the same, because its lines would run together. Open: ZP-5, which needs `zoom-limit`, and the check above.

### `patch-filter`: only the patches that matter now

**As** a player in Advanced, **I want** to see only what is on, or what is not applied yet, **so that** I can check my choices before Apply.

**Is it needed?** Not much today: 17 or 18 patches in three columns fit in the window at its normal size. No player asked for it. It helps at 1000 by 540, and before an Apply.

**Rules**
- **FT-1** All, On, Off and Not applied yet, above the columns. The search is left out: it would find one of 18 names that are all in view.
- **FT-2** "Not applied yet" shows only while something waits, with its number.
- **FT-3** A patch that is switched while the filter is on stays in view until the filter is clicked again. It does not vanish under the pointer.
- **FT-4** "All on" and "All off" are off while a filter hides patches of the column. Otherwise they would change what the player cannot see.
- **FT-5** The filter is not saved. A start, a change of game or mode shows all patches.
- **FT-6** It changes no choice, and Apply always writes all that is on. The button's number counts hidden patches too.

**Accepted when**
- *Given* the filter On, *when* a patch is switched off, *then* it can be switched on again at the same place.
- *Given* any filter, *when* Apply runs, *then* the game files are the same as without it.

**Built** on 2026-12-26. Choices made while building it:
- The button "Not applied yet" also stays while it is chosen, so that it does not vanish when the last change is taken back. When a run ends and nothing waits, all patches show again.
- A patch that matches later comes in, such as one that a preset turned on. A patch that is opened from elsewhere shows too, because its settings are beside the list.
- A column without a tile says "None".

## Decisions

1. **Agreed** on 2026-12-23: the colors, the mark, the summaries and the corrected sketch are in the approved [prototype](../design/ui-ux-prototype.html), with the rules and texts of the approved design. The one in `artifacts` is not in git and is not used. The owner also agreed to the name FunGaming VN with its mark, and to the six patches of Balanced, so `gold-style` and `quick-presets` wait for no decision.
2. **Decided** on 2026-12-26: the owner had `patch-filter` built. The recommendation was to wait until someone asks.
