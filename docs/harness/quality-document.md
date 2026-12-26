# Quality document

How well each part can be trusted, by evidence. Update a grade when the evidence changes, not when the code looks better.

- **A**: automatic checks cover the main behavior and its failures.
- **B**: automatic checks cover part of it, or a recorded manual check covers all of it.
- **C**: it builds, and nothing more is recorded.
- **D**: known to be broken.

Graded 2026-12-22 on top of 1883ad3, on macOS, without a game install.

| Part | Grade | Why | Next step |
|---|---|---|---|
| Patch catalog and tables | A | `check.cs` compares catalog, feature list, README, notes and columns | |
| Saved settings | A | `KeptChoicesTests` takes every option of every patch through the settings file, alone and mixed, and the older format of Monster Icons. 15 planted bugs each failed a test. `check.cs` covers the file, defaults and invalid values | |
| Backup store | B | `check.cs` covers write, read, uncommitted sessions and delete. `InstallTests` covers several installs, backups from 1.2.4 and older, and moved and copied games. `LostBackupTests` covers deleted backups and archives, and `WrongGameTests` installs patched under the wrong game | Broken archives and a damaged list: `backup-repair` |
| Apply and restore | B | Tests on a generated install: repeat, turn off, restore, game updates, crashes. Eight planted bugs each failed a test | Run the tests on Windows with the real Oodle, then try a copy of a real install |
| Bundle writing | B | Tests cover `PatchIndex`, including its use of LibBundle3 internals, with Oodle replaced on macOS | As above |
| GGPK writing | B | The tests of applying, restoring and backups run on a generated `Content.ggpk` too, and a reader of its own checks that the archive stays well formed. Three planted bugs each failed a test. `PatchArchive` uses LibGGPK3 internals that a package update can break; the tests would show it | Try a copy of a real one in the game |
| Folder walk of Effects, Particles and Microtransactions | B | `KeepTogetherTests` applies Effects and Particles to kept, other and excluded folders on a generated install, and `ShopFoldersTests` does it with Microtransactions | A count on a copy of a real PoE 1 install |
| Patch transforms | B | `PatchSampleTests` compares what each kind of edit writes with short samples made from the code; 21 planted bugs, there and in the readers, each failed a test. Whether real files still look like the samples is not tested | `scripts/game-check.cs` on both games, then `play-check.md` |
| Game data readers | B | `GameTableTests` covers `Dat64`, `StatDescriptionFile` and `MinimapIconSheet` on generated files and on damaged ones | A check of the lists on both real games |
| Window | B | `--render` draws it, and a person or agent looks | Render with a real game path, for the icon, unique item and mod lists |
| Release build | B | `ReleaseExeTests` starts the exe on GitHub on every push and applies a patch to a generated game with it. `ReleaseWindowTests` clicks Apply, Restore original, Reset, Undo reset and the language in its window; four planted faults each failed a test | Look at its window on Windows, and an Apply on a copy of a real game |

## Known gaps

- `GameIndex.GameOf` tells the two games apart by table paths known only from the code. If it is wrong for a real file, Apply is off for it.
- When the whole backup folder is deleted by hand, the mark in the game stops the next Apply (`patched-elsewhere`). A game that version 1.2.4 or older patched has no mark until its next Apply: there the app can only ask.
- What each patch does to the frame rate is not measured: `speed-check.md` says how, and nobody has done it.
- A comment in `MonsterIcons.cs` cites `Agents/docs/game/legion.md`, which is not in this repository.
- `dotnet format whitespace` reports two files: `UniqueItems.cs` and `GitHubUpdateChecker.cs`.
