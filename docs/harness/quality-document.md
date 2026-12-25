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
| Saved settings | B | `check.cs` covers the file, defaults, invalid values and 5 of the patches' own options | Round trips for Color Mods and Monster Icons, with its older format |
| Backup store | B | `check.cs` covers write, read, uncommitted sessions and delete. `InstallTests` covers several installs, backups from 1.2.4 and older, and moved and copied games. `LostBackupTests` covers deleted backups and archives, and `WrongGameTests` installs patched under the wrong game | Broken archives and a damaged list: `backup-repair` |
| Apply and restore | B | Tests on a generated install: repeat, turn off, restore, game updates, crashes. Eight planted bugs each failed a test | Run the tests on Windows with the real Oodle, then try a copy of a real install |
| Bundle writing | B | Tests cover `PatchIndex`, including its use of LibBundle3 internals, with Oodle replaced on macOS | As above |
| GGPK writing | B | The tests of applying, restoring and backups run on a generated `Content.ggpk` too, and a reader of its own checks that the archive stays well formed. Three planted bugs each failed a test. `PatchArchive` uses LibGGPK3 internals that a package update can break; the tests would show it | Try a copy of a real one in the game |
| Folder walk of Effects, Particles and Microtransactions | B | `KeepTogetherTests` applies Effects and Particles to kept, other and excluded folders on a generated install | The same for Microtransactions, and a count on a copy of a real PoE 1 install |
| Patch transforms | C | Need game text; comments record manual checks from Nov and Dec 2026 | Tests on short samples of each file format |
| Game data readers | C | The benchmark runs `Dat64` and `StatDescriptionFile` but does not check results | Tests on generated tables and broken input |
| Window | B | `--render` draws it, and a person or agent looks | Render with a real game path, for the icon, unique item and mod lists |
| Release build | C | The exe builds; it was not started | Start it on Windows after each package change |

## Known gaps

- `GameIndex.GameOf` tells the two games apart by table paths known only from the code. If it is wrong for a real file, Apply is off for it.
- Deleting the whole backup folder by hand while patches are applied cannot be noticed: the next Apply takes patched files for originals.
- What each patch does to the frame rate is not measured: `speed-check.md` says how, and nobody has done it.
- CI runs only on release tags, so nothing checks an ordinary push.
- A comment in `MonsterIcons.cs` cites `Agents/docs/game/legion.md`, which is not in this repository.
- `dotnet format whitespace` reports two files: `UniqueItems.cs` and `GitHubUpdateChecker.cs`.
