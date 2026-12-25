# Part 19: names instead of paths, and less in each other's way

Three features from looking at the window with one real PoE 2 file, and from the history of this repository, both on 2026-12-23.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| The player opens Effects or Particles | A list of 169 or 123 paths, such as `metadata/effects/environment/act5/entrance_portal`. It does not say what a player would see | Seen; #75 asks which folder keeps an effect | `folder-names` |
| Two sessions finish a feature on the same day | Both change the same few files. Of the last 40 commits, 35 changed `feature_list.json` and 34 `requirements.md`. Merging two branches gave conflicts in three files, none of them in code | Measured | `one-file-each` |
| The player chooses the game file, or has just applied | Mod lines, unique items and icons are each read again, about 2 seconds each. Until the icons are there, Monster Icons shows names such as `LootFilterMediumOrangeCircle` | Measured | `open-once` |

| | Feature | Can lose data | Size |
|---|---|---|---|
| **Next** | `one-file-each` | No | S |
| **Built** | `folder-names` | No | M |
| **Later** | `open-once` | No | S |

### `folder-names`: what a kept folder is

**As** a player, **I want** kept folders by what they show, **so that** I can keep or hide one without knowing the files.

**Rules**
- **FN-1** The list has groups, in this order: Bosses, Monsters, Ground, Portals and waypoints, Leagues, Skills, Surroundings, Other. Each shows how many of its folders are kept, and opens with a click.
- **FN-2** A row shows a plain name, with the path below it in small letters.
- **FN-3** Names and groups are a table in the code. A folder that is not in it shows its path only, under Other. The app never makes up a name from a path.
- **FN-4** A name is entered only by someone who saw the effect in the game, or when the folder name leaves no doubt. A comment says which of the two.
- **FN-5** Search finds the name and the path.
- **FN-6** Only the display changes. The saved settings hold the same paths, and Apply gives the same bytes.
- **FN-7** `scripts/check.cs` fails when the table names a folder that is in no built-in list.

**Accepted when**
- *Given* the built-in lists of both games, *when* the panel opens, *then* every folder is in exactly one group.
- *Given* a folder that the player added, *then* it is under Other with its path, and can be removed as today.

**Relation.** `folder-search` finds folders of the game that are not kept yet, and can use the same names. `lists-that-fit` leaves out folders this game does not have. `ground-dangers` and `things-to-find` take their folders out of the list, so build them first.

**Recommendation.** Start with the groups, which can be done from the paths. Names can follow a few at a time.

**Built** 2026-12-23, before `ground-dangers` and `things-to-find`: both wait for a look in the game, and only take rows out of the table later. Choices made while building it:
- All names come from the name of the folder. Nobody looked at them in the game yet. Folders whose name leaves a doubt, such as `tulandashboss`, have a group but show only their path.
- A long list starts closed except Other, where the player's own folders are. A list of up to 12 folders starts open.
- A group opens by itself when a folder in it needs a decision, and when a folder is added to it. It can be closed again.
- A group without folders is not shown.
- `scripts/check.cs` also fails when a built-in folder has no group.

### `one-file-each`: features that do not share a file

**As** a developer with several sessions at work, **I want** each feature in its own file, **so that** merging does not mean solving the same conflict each time.

**Rules**
- **SF-1** Each entry of `feature_list.json` becomes `docs/features/<id>.json`, with the same fields but the id.
- **SF-2** Each part of `requirements.md` becomes `docs/product/parts/NN-name.md`. Build order, rules for every feature and questions stay where they are, and link to them.
- **SF-3** An unreleased change is one file in `docs/changes`, and `scripts/release.cs` puts them together. `CHANGELOG.md` changes only for a release.
- **SF-4** The handoff says what is in progress and what comes next. What is built is in the feature files, not told again.
- **SF-5** `scripts/check.cs` checks the same as today, and that every rule code belongs to one feature only.
- **SF-6** `AGENTS.md`, the clean-state checklist and the rubric name the new places in the same commit.

**Accepted when**
- *Given* two branches that each finish a different planned feature, *when* both are merged, *then* there is no conflict outside the code.
- *Given* the move, *then* no feature, rule or evidence is missing: a script compares the entries before and after.

**When.** Only while no other branch is open, or each of them gets a conflict in every file that moved.

**Built** on 2026-12-25. Choices made while building it:
- Four codes were used twice, not one. `small-screens` has SM now, `partial-result` PA, `start-check` RT and `recover-originals` OG.
- A feature may go on with the numbers of another one, as BC-8 of `last-backup-check` does after BC-7. What the check refuses is the same number twice.
- What the handoff said about one feature is in its file, as `notes` and `open`.
- The number in front of the name in `docs/changes` gives the order in the changelog.

### `open-once`: read the game file once

**As** a player, **I want** the lists to be there when I open a panel, **so that** I do not wait three times.

**Measured** on a `Content.ggpk` of 155 GB, on one PC, in milliseconds, three rounds:

| Read | Time |
|---|---|
| Opening the file, without reading a list | 1,241 to 1,684 |
| Mod lines | 1,817 to 2,492 |
| Unique items | 1,295 to 1,741 |
| Icon pictures | 1,632 to 1,871 |
| All three at once | 5,049 |

Most of each time is the opening, which is done anew for every list.

**Rules**
- **OO-1** Lists that are needed at the same time are read with one opening.
- **OO-2** After that the file is closed. The app never keeps the game file open while nothing runs.
- **OO-3** A list that fails does not stop the others, and says so as today.
- **OO-4** Until the pictures are there, an icon button shows an empty frame and not a name. Names stay where a picture could not be read.
- **OO-5** After an Apply, the old lists stay visible until the new ones are read.

**Accepted when**
- *Given* the same file and PC, *when* all three are read, *then* it takes less than 3 seconds.
- *Given* an Apply, *when* it ends, *then* Color Mods shows its lines the whole time.

**Limit.** This saves seconds, and nobody has complained.

**Built** 2026-12-25 (`GameLists`). Opening one of these panels also reads the lists of the others, its own first. A read ends only when its list is there and, for the last one, the file is closed; a run waits for them. On one PC, only reading, three rounds each, in milliseconds:

| Game file | One after another | Together | First list |
|---|---|---|---|
| PoE 2, `Content.ggpk` of 148,541 MB | 4,437 to 4,969 | 1,769 to 1,937 | 1,438 to 1,622 |
| PoE 1, `Content.ggpk` of 76,003 MB | 3,128 to 3,213 | 1,227 to 1,300 | 1,016 to 1,092 |
