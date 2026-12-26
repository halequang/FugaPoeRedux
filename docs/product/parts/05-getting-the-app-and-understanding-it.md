# Part 5: getting the app, and understanding it

Five more gaps, found on 2026-12-22 by following a release from the tag to a player who reads the panel. "Computed" means that the default colors were compared with a published simulation of color blindness (Machado and others, 2009) and the CIE76 color difference.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Publish a release | A tag builds and publishes at once. No test runs, the version is not compared with the tag, and the changelog is text in the workflow that still describes 1.2.4. Built | Read | `safe-release` |
| Download the exe | It is not signed, the release gives no checksum, and the README does not say what Windows may show | Read | `trusted-download` |
| Read what a patch does | 10 of 18 descriptions name a game file or a file type, such as `postprocessuber.hlsl`. None says what the player may miss | Read | `plain-notes` |
| See colored mods | With one form of red-green color blindness, Annoying and Good differ by 2.3 and Great and Neutral by 3.6. With normal sight it is 75.9 and 57.2 | Computed | `clear-colors` |
| Play in another language | Mod lines and uniques are listed and searched in English only, and the name on the map is English too | Read | `own-language` |

| | Feature | Size |
|---|---|---|
| **Built** | `safe-release` | S |
| **Built** | `release-rehearsal` | S |
| **Now** | `trusted-download` | S |
| **Next** | `plain-notes` | S |
| **Next** | `clear-colors` | M |
| **Later** | `own-language` | L |

### `safe-release`: only a tested version is published

**As** the owner, **I want** a release to stop when something is wrong, **so that** a mistake does not reach every player's game files.

**Rules**
- **RL-1** The release runs the build, the tests and `scripts/check.cs` on Windows, with the real Oodle. If one fails, nothing is published.
- **RL-2** It stops when `Version` in `PoeRedux.Shell.csproj` is not the tag.
- **RL-3** The changelog comes from a file with one section per version. Without a section for this version, it stops.
- **RL-4** The release is created as a draft. The owner reads it, starts the exe once and publishes it. The app's update check does not see drafts.
- **RL-5** The checks of RL-1 also run on every push, without publishing.

**Accepted when**
- *Given* a failing test, a wrong version or a missing changelog section, *when* a tag is pushed to a test repository, *then* no release appears, and the log names the reason.
- *Given* a correct tag, *then* a draft with the right changelog and one exe appears.

**Check first.** `init.sh` was never run in Git Bash on Windows.

**Built** on 2026-12-22. `check.yml` runs on GitHub; `release.yml` has not run yet. Choices made while building it:
- `check.yml` runs `./init.sh` on Windows for every pushed branch, and `release.yml` calls it first.
- `scripts/release.cs` compares the tag with `Version` and takes the text from `CHANGELOG.md`. It can be run by hand before a tag.
- The draft is made with GitHub's own `gh`, so no program of a third party can write to the releases.

### `release-rehearsal`: a release is not the first run of its steps

**As** the owner, **I want** the steps of a release tried on every push, **so that** they do not fail for the first time on the day of a release.

**The problem.** `release.yml` runs only for a tag, and never ran. Its steps were read, but not tried together.

**Rules**
- **RR-1** All steps up to the upload are in `scripts/build-release.sh`. `release.yml` and the rehearsal both run it, so that they cannot differ.
- **RR-2** On every push, `scripts/rehearse-release.sh` makes a release 99.0.0 in a copy of the tree: collected changes, version, exe, SHA-256 and notes. It makes no tag, publishes nothing and changes nothing in the tree.
- **RR-3** It proves that a release stops, before anything is built, for a tag that is not the version, for a change that was not collected, for a tag such as v1.2.5-beta, and for a version without a text.
- **RR-4** The tests of `start-release` start this exe. The app accepts its name and finds the changes in its notes.

**Limit.** The last step, which uploads the draft, still never ran. That needs a tag in a test repository.

### `trusted-download`: know that the file is the real one

**As** a player who downloads a tool that changes game files, **I want** to check it, **so that** I do not run a fake or give up at a warning.

**Rules**
- **TD-1** Each release shows the SHA-256 of its exe, computed by the release itself.
- **TD-2** The README says how to compare it, with one command for PowerShell.
- **TD-3** The README says what Windows may show for an unsigned program, and that the file should be opened only if the checksum matches.
- **TD-4** It never tells players to turn off their antivirus or Windows protection.
- **TD-5** The README and the app name one place to download from.

**Accepted when** someone who does not know the app downloads it, checks it and starts it with only the README.

**Check first.** What Windows 10 and 11 really show for the current exe. It was not seen, only expected.

**Open.** Signing would remove the cause, but a certificate costs money each year and belongs to a person or company. That is for the owner, and TD-1 to TD-5 help without it. TD-5 is decided: the README and the app point to the fork's releases.

### `plain-notes`: say what the player gets and gives up

**As** a player, **I want** each patch described by what I will see, **so that** I can choose without knowing game files.

**Rules**
- **PN-1** The panel says in one or two sentences what changes on the screen, and then what may be missed: "Hides skill and monster effects. Some boss attacks are easier to miss."
- **PN-2** File names and types move to a "Details" part that starts closed. They stay correct: experienced users and bug reports need them.
- **PN-3** A loss is named only when it was seen in the game or reported. The source is in a comment, as with the notes of today.
- **PN-4** Gains in speed are not claimed until someone measured them.
- **PN-5** `PatchNotes.cs` stays the one place for these texts, and `scripts/check.cs` fails when a patch lacks one.

**Accepted when** three players who do not know the app can say, for each patch, what they would see and what they could miss.

**Relation.** `effect-presets` shows its own warning about speed. Both texts must agree.

### `clear-colors`: colors everyone can tell apart

**As** a player who sees red and green alike, **I want** colors that I can tell apart, **so that** I do not take a bad mod for a good one.

**Rules**
- **CC-1** Color Mods offers two color sets: the one of today and "Easy to tell apart". One click sets all five group colors.
- **CC-2** In the second set, any two groups, and each group and the game's own blue, differ by at least 20, with normal sight and with each of the three simulated forms.
- **CC-3** Each of its colors has a contrast of at least 4.5 to 1 on black.
- **CC-4** When the player picks two colors that are closer than 20 with normal sight, the panel says which two. It does not forbid them.
- **CC-5** Colors that the player has set never change by themselves. Going back to them after CC-1 is one click.

**Accepted when**
- CC-2 and CC-3 are tests that compute the numbers from the set in the code.
- A color-blind player can name the group of ten lines in a screenshot from the game.

**Checked.** A search found five colors whose smallest difference is 38, so CC-2 is possible. The set still has to be chosen by eye, with Dangerous as a red.

**Built** on 2026-12-23. Choices made while building it:
- Each color of the second set is of the same kind as today: red, yellow, a pale green, cyan and a dark purple. The smallest difference is 34 with any sight, and the lowest contrast 4.7 to 1. Neutral is the darkest, because it matters least.
- CC-4 compares with the game's own blue too.
- CC-5: Custom brings the last own colors back until the app is closed, also after a Reset.
- CC-1: the sets are behind "Colors", after the groups, and a short window hides the preview. In a row of their own, with the row of `bulk-select`, they left 58 pixels for the list in the smallest window. Now it is 188.
- The standard set stays as it is, and stays the default. Nobody with color blindness has looked at the second one yet.

**Open.** Dangerous has the lowest contrast of the five today, 4.1 to 1, though it matters most. Should the default become lighter? It would change the look for everyone who never set a color.

### `own-language`: names as the player's game shows them

**As** a player of the German game, **I want** to search in German, **so that** I find the line I see on my map.

**Rules**
- **OL-1** Color Mods and Unique Items get a language choice, with the languages that the game's own files hold. It starts with English.
- **OL-2** Lists and search use the chosen language. Search also finds the English name.
- **OL-3** The name that Unique Items puts on the map is the one of the language the game runs in.
- **OL-4** Saved settings keep the keys of today, so that a change of language loses nothing.
- **OL-5** A name without a translation is shown in English.

**Accepted when**
- *Given* the German client, *when* a selected unique drops, *then* the map shows its German name.
- *Given* settings made in English, *when* the language changes, *then* the same lines and items are chosen.

**Known.** Coloring already works in every language: the patch edits all of them. Only the lists and the names on the map are English.

**Check first.** Where the games keep translated unique names. Each language has its own string tables, but the tables with item names were not looked at.

**Open.** Does anybody need it? No issue asks for it, but the screenshot in #73 is from a Russian game, and #13 is written in Russian.
