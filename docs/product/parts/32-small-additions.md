# Part 32: dangerous-mod summary, large-backup confirm, spec-link check, and OS language detect

Four features for clearer mod-color summaries, warning before multi-gigabyte backups, keeping `feature_list.json` in sync with specs, and automatic first-run Vietnamese detection.

| | Feature | Size | Needs first |
|---|---|---|---|
| **1** | `first-run-language-detect` | S | `two-languages` |
| **2** | `check-feature-spec-links` | S | Nothing |
| **3** | `color-mods-danger-summary` | S | `two-languages` |
| **4** | `large-backup-confirm` | S | `disk-space-check` |

### `first-run-language-detect`: default to Vietnamese on Vietnamese Windows

**As** a Vietnamese player opening PoeRedux for the first time, **I want** the app to start in Vietnamese automatically if my Windows UI language is Vietnamese, **so that** I can read the setup wizard right away.

**Rules**
*Already built when this was planned: it is LG-2 of `two-languages` (`Program.Main`, `Phrase.SystemLanguage`), found on 2026-12-25.*

- **FL-1** When `settings.json` has no saved `Language`, select `"vi"` if `CultureInfo.CurrentUICulture.TwoLetterISOLanguageName` is `"vi"`, otherwise `"en"`.
- **FL-2** Keep `CultureInfo.CurrentCulture` as `en-US` so numbers, decimals, and game data parsing are never affected.

**Accepted when** *given* no `settings.json` and mocked `CurrentUICulture = vi-VN`, *when* the app starts, *then* the wizard opens in Vietnamese while `1.2` zoom still formats with a dot.

### `check-feature-spec-links`: verify every `feature_list.json` entry in `scripts/check.cs`

**As** a maintainer, **I want** `scripts/check.cs` to verify that every entry in `feature_list.json` points to an existing `spec` file containing its `id`, **so that** specs and tasks never drift apart.

**Rules**
- **CS-1** `scripts/check.cs` checks every feature's `spec` path exists on disk and contains the feature `id` (when `spec` is set).
- **CS-2** Fails with a clear message naming any broken `id` or missing `spec` file.

**Accepted when** `./init.sh` passes with all 168+ features, and fails if a feature's `spec` points to a missing file.

**Built** on 2026-12-24. Before it, only planned features were checked. What counts is the section `### ` with the id, not the id somewhere in the file: other sections name it too. The oldest features have no `spec`, and that is no fault; a planned one needs it.

### `color-mods-danger-summary`: show dangerous mod count in the Color Mods summary

**As** a player glancing at the `Color Mods` tile or Basic card, **I want** to see how many `Dangerous` mod lines are active, **so that** I know my danger highlights are on.

**Rules**
- **CD-1** Update `ColorModsViewModel.Summary` to include the `Dangerous` count when `> 0` (e.g. `"94 lines · 67 dangerous"` / `"94 dòng · 67 nguy hiểm"`).
- **CD-2** Falls back to `"94 lines"` if zero `Dangerous` lines are selected.
- **CD-3** While the change is not applied, the tile says `"94 lines · not applied yet"` without the count: at the smallest width there is no room for both, and what is not applied matters more.

**Built** on 2026-12-25, for the tile in Advanced. The card in Basic shows no summary of lines, so it has no count.

**Accepted when** selecting 67 dangerous lines and 27 others shows `"94 lines · 67 dangerous"` in EN and `"94 dòng · 67 nguy hiểm"` in VI.

### `large-backup-confirm`: confirm before backing up more than 1 GB of new originals

**As** a player who enabled all `Effects` and `Particles` on `Content.ggpk`, **I want** a confirmation if Apply will copy over 1 GB of new originals, **so that** I am not surprised by disk usage or wait time.

**Rules**
- **BW-1** If newly backed-up originals in the planned `Apply` exceed `1 GB`, ask once before writing, with the size and the drive (`EN` / `VI`). "Cancel" ends the run like the button Cancel (CA-2). The size is counted before compression, as in Try, so the text says "up to".
- **BW-2** Originals that are already in the backup do not count. Try and Restore never ask.

**Accepted when** *given* a mocked Apply planning `1.2 GB` of new originals, *when* Apply is clicked, *then* BW-1 prompts before any file is written.
