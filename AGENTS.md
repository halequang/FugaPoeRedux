# PoeRedux: guide for agents

PoeRedux is a Windows desktop app (.NET 10, Avalonia 12) that edits the game files of Path of Exile 1 and 2 and can put the originals back. This file holds the rules. What the app does for players is in [README.md](README.md).

## Session

1. Read [session-handoff.md](session-handoff.md), then `git log --oneline -10`.
2. Run `./init.sh`. If it fails before you changed anything, fix or report that first.
3. Work on one feature. For a `planned` one, read its section in its `spec` file first, and name the rules it covers, such as BI-2, in the tests. Set it to `in_progress` in its file in [docs/features](docs/features/README.md); add a file if it is new.
4. Check it as its `verify` field says. Set `passing` only with `evidence`: date, what you ran, the result.
5. Put how the code works into `notes` and what nobody checked yet into `open` of the feature. A change that players notice gets a file in [docs/changes](docs/changes/README.md).
6. Go through [clean-state-checklist.md](clean-state-checklist.md). The handoff only says what is in progress and what comes next.

## Commands

| Command | Use |
|---|---|
| `./init.sh` | Debug build, tests and `scripts/check.cs`. Run it before and after every change. |
| `./init.sh --render` | Also draws the window to `artifacts/render`. Run it after UI changes and look at the PNGs. It opens a window briefly. |
| `./init.sh --publish` | Also builds the release exe. Run it after changes to packages, project files, JSON or reflection. |
| `dotnet test --project PoeRedux.Tests` | Only the tests. |
| `dotnet run -c Release scripts/benchmark.cs` | Core timings. Use `--save-baseline` before a performance change. |
| `dotnet run scripts/game-check.cs -- <game file>` | Every patch on a real game, only reading. Run it on both games before a release. `--save` keeps the numbers to compare with. |
| `scripts/rehearse-release.sh` | A release up to the upload, in a copy of the tree, into `artifacts/rehearsal`. Run it after changes to a release script or workflow. |
| `scripts/cleanup.sh` | Reports leftovers. `--apply` deletes build output. |

The tests run `PatchRunner` and `PatchIndex` on a small generated install (`PoeRedux.Tests/TestGame.cs`) with patches made for the test. `ArchiveTests.cs` runs the tests of applying, restoring and backups again on a generated `Content.ggpk`; add a class there for a new one that writes game files. `scripts/check.cs` covers the catalog, settings and backup store. Neither covers what a real patch does to real game files.

On Windows the tests use the real `oo2core.dll`. There is no Oodle for macOS and Linux, so the build compiles a stand-in there with `cc`; compression itself is then not tested.

## Map

- `PoeRedux.Core/Patches`: one class per patch. `Infrastructure/` has `IPatch`, `PatchPlan`, `PatchCatalog` and the base classes `SwitchPatch` and `FolderSweepPatch`.
- `PoeRedux.Core/Services`: `PatchRunner` (apply and restore), `PatchIndex` and `PatchArchive` (writing bundles and GGPK), `BackupManager`, `GameIndex` (opening), `GameCheck` (every patch without writing, for `scripts/game-check.cs`), `GameFinder` (installs of Steam, Epic and standalone), `AppSettings`, `RunLog`, `AppUpdater`.
- `PoeRedux.Core/Data`: readers for the game's table, stat description and icon formats.
- `PoeRedux.Tests`: xunit tests. They run one at a time, because `BackupStore.BackupDirectory` is static.
- `PoeRedux.Shell`: views, view models, and `Debugging/RenderMode.cs`, whose `@` ids draw special window states. A Debug build started with `--data <folder>` opens the real window with its settings, backups and logs in that folder: use it to try the app by hand, with `--apply poe1` after the folder for the small window of a shortcut.

## Safety rules

- Never run Apply, Restore or Delete backup on a real game install unless the user asks for it. Use a copy.
- Never touch `%LOCALAPPDATA%\PoeRedux`. Its backups can be the only way to undo a patch. Tests and scripts that write call `AppFolder.StayOut` first; after it, setting a path to that folder throws. Do not work around it.
- Pushing a `v*.*.*` tag builds a release as a draft, and the owner publishes it by hand. Push one only when the user asks. Before it, set `Version` in `PoeRedux.Shell.csproj`, run `dotnet run scripts/release.cs -- --collect 1.2.5`, which moves `docs/changes` into `CHANGELOG.md`, and then `dotnet run scripts/release.cs -- v1.2.5 artifacts/notes.md` with the new tag.

## Invariants

Apply and restore:

- The write order in `PatchRunner.Run` is what makes a crash recoverable: originals reach the disk, then the backup list with the new hashes, then the index, and only then are old hashes dropped. Each is flushed to the drive before the next. The crash tests hold this in place; add one when you add a step.
- The index changes in one step, or can be finished. `SwapStream` writes a new `_.index.bin` beside the old one and swaps them. `HeldStream` holds back every change to used bytes of `Content.ggpk` until a journal of them is on the drive; while it is there, only `UnfinishedRun.Repair` writes to that game.
- A file the game replaced after an Apply never gets its old original back. Unknown bytes in PoeRedux's own bundles are damage, not a replacement: Apply stops, and Restore keeps the backup.
- Patches always start from the original bytes, so applying twice gives the same result.
- A backup belongs to one install, by the path of its game file. Open it with `BackupStore.Open(game, path, index)`, so that a moved game or a backup from 1.2.4 is recognised by the bytes it wrote.
- Delete backup keeps the list of files that are still patched (`BackupEntry.Lost`). Apply must refuse them: a patched file never becomes an original.
- A game whose `InstallMark` names a backup that this Windows account does not have is never written to. The mark changes in the same `index.Save` as the patches.
- A file is patched only as the game it is from, and never while the other game's backup lists bytes that are in it (`BackupStore.CheckOtherGame`).
- `PatchIndex` writes only to `Folders/PoeRedux_N.bundle.bin`. It never appends to the game's bundles or another tool's.
- Added files live only under `metadata/poeredux/`; `PatchPlan.IsObjectPath` enforces it.

Patches:

- A released `Id` never changes: saved settings use it.
- A transform runs on worker threads. It must not modify its input or shared state, and returns null when it finds nothing to change. The "nothing found" warning depends on that null.
- `SaveSettings` returns null when all options are at their defaults. `LoadSettings` ignores invalid values and never throws.
- The two games differ. State which one you checked, and when, as the existing comments do.

Build:

- Release is fully trimmed. JSON goes through a source-generated context or `JsonNode`, never reflection. Debug does not show trimming faults. `ReleaseExeTests` starts the release exe on GitHub on every push.
- `AppUpdater` installs only the asset that `scripts/build-release.sh` makes, with the hash GitHub gives. Keep its name `PoeRedux-<tag>-win-x64.exe` in both places.
- Keep `CETCompat` false and `AssemblyName` `PoeRedux`; the project file says why.

## Adding a patch

1. Add the class in `PoeRedux.Core/Patches` and register it in `PatchCatalog`, only for games that have its files.
2. Add its id to `Columns` in `PatchItemViewModel.cs`, to `PatchNotes.cs` and to `PresetCard.Word`.
3. If it has options and is not a `SwitchPatch` or `FolderSweepPatch`, add a view model to `SettingsViewModel.For` and a view.
4. Add it to the README table, `docs/features` and a round of [play-check.md](docs/harness/play-check.md).

`scripts/check.cs` or a test fails when step 2 or 4 is missing.

## Style

Match the code around you: short comments that give the reason, XML docs on public types, `StringComparison.Ordinal` for game text.

A text that the player sees is written as `T("...")` or `T($"...")` in code and `{l:T '...'}` in a view, and gets its Vietnamese in `Vietnamese.cs`. Keep it a `Phrase` for as long as it is stored, so that it follows the language. Log texts stay plain English. `TwoLanguagesTests` fails when a translation is missing.

`dotnet format` already reports whitespace in `UniqueItems.cs` and `GitHubUpdateChecker.cs`; do not mix that cleanup into other changes.

What to build next, and why, is in [docs/product/roadmap.md](docs/product/roadmap.md) and [docs/product/requirements.md](docs/product/requirements.md). The session that tests the patches in the game is in [docs/harness/play-check.md](docs/harness/play-check.md), and the one that measures their speed in [docs/harness/speed-check.md](docs/harness/speed-check.md). Quality grades are in [docs/harness/quality-document.md](docs/harness/quality-document.md). Reviews follow [docs/harness/evaluator-rubric.md](docs/harness/evaluator-rubric.md).
