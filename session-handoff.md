# Session handoff

The current state for the next session. Rewrite it each time; git keeps the history.

**Updated:** 2026-12-23, on `merge/main-into-shared`: `main` merged into `feature/backup-per-install` (app version 1.2.4)

## State

- Debug build: 0 warnings. `./init.sh --all` passes on macOS with SDK 10.0.405.
- App code, `reapply-notice`: when the app opens, the status bar says if the game replaced patched files (`GameIndex.CountReplaced`, `MainWindowViewModel.CheckReplaced`).
- App code, `backup-per-install`: each install has its own backup (`BackupStore.Find`, `Open`; `GameIndex.Check`). `PatchRunner.Run` and `Restore` now take the store. How it differs from the plan is in `requirements.md`.
- App code, performance, from another session: `ReadRanges` in `PatchRunner`, used by `PatchIndex`, and the folder walk in `FolderSweepPatch` and `GameTree`. `KeepTogetherTests` covers the folder walk.
- App code, one fix in `PatchRunner`. Files that hold their known original, after a crash or a Verify integrity, are no longer reported as "re-patched after a game update", backed up twice or counted as patched.
- Added: the agent harness (guides, feature list, `init.sh`, `scripts/`, `docs/harness/`, an LF rule in `.gitattributes`) and `PoeRedux.Tests` with about 900 tests, 115 of them the same tests on a generated `Content.ggpk`. `global.json` only selects the test runner that xunit 4 needs.
- App code, `all-on-safe`: "All on" no longer turns on Black Screen (`IPatch.Experimental`).
- App code, `lost-backup-guard`: after Delete backup the list stays, with entries marked `BackupEntry.Lost`, and Apply stops with `LostBackupException` until the game files are verified.
- App code, `missing-uniques`: Unique Items leaves out selected items that the game does not have (`UniqueItems.Missing`). The Apply result is made in `MainWindowViewModel.AppliedNotice`.
- App code, `nothing-chosen`: a patch that is on with no option chosen (`IPatch.NothingChosen`) says so in its row and in the Apply result, and is not reported as "nothing found".
- App code, `wrong-game`: Apply is off for a file of the other game (`GameIndex.GameOf`, `MainWindowViewModel.WrongGameText`), and `BackupStore.CheckOtherGame` stops work on an install patched under the other game.
- App code, `find-game`: without a game file, `GameFinder` looks for installs, and the window fills in the one it finds or lists several (`MainWindowViewModel.FindInstallAsync`).
- App code, `start-check`: at the start the app loads Oodle once (`OodleCheck`). If that fails, it says what is missing and keeps Apply and Restore off (`MainWindowViewModel.OodleProblem`).
- Release, `safe-release`: `check.yml` runs `./init.sh` on Windows for every pushed branch. A tag makes a draft with the text from `CHANGELOG.md`, after `scripts/release.cs` compared it with `Version`.
- App code, `window-position-remember`: `WindowPlace` has the decisions, `MainWindow.KeepPlace` and `PlaceToSave` feed it. It looks a moment after a move, because Windows moves a window before it says that it is maximized or minimized.
- App code, `start-game`: "Start PoE 2" after a run that worked (`MainWindowViewModel.Start.cs`, `GameFinder.SteamLink`). `Notice.GameIsReady` marks such a run, so a new command that patches or restores has to set it. The render id is `@start`; with a path to any file it also shows "Problem in the game?". The owner still has to start both games with it from Steam on Windows, and to look that an Epic or standalone install has no button.
- `TryCommand` follows `ApplyCommand` (constructor of `MainWindowViewModel`): "Try" stayed grey after the first game file was chosen, until a restart.
- App code, `small-screens`: the window opens no larger than the free part of the screen, can be 540 high, and its size is saved once the user changes it (`WindowSize`, `MainWindow.FitToScreen`).
- App code, `true-log`: a log names the version of the app and of Windows, each stage when it starts (`RunLog.Stages`, flushed to the drive) and the files each patch planned (`PatchResult.Planned`). An error that ends the app gets its own log (`RunLog.Crash`, from `Program`), and the next start says so once. `--data <folder> --crash` tries it in a Debug build. On branch `feature/true-log`.
- App code, `undone-on-purpose`: the notice about replaced files has the buttons "Apply again" and "Leave it" (`AsksAboutReplaced`). "Leave it" is Restore, and asks first when files are still patched (`InstallCheck.StillPatched`). The render id is `@replaced`.
- App code, `launcher-loop`: Apply keeps a hash of the names and sizes of the game's bundles in the backup list (`BundleList`, `BackupStore.RecordApply`), and the check at the start says who replaced the files (`InstallCheck.ReplacedBy`). The render ids are `@putback` and `@loop`.
- App code, `leave-clean`: `Removal` restores every install and deletes the app's files; `RemoveFilesAsync` asks, and `Program.Main` deletes the lock file last. A new kind of file in the app's folder must be added to `Removal.DeleteFiles`. The render id is `@remove`.
- Patches, `corpse-boss-revive`: Corpses and Black Screen draw a monster again in `on_revive`, not only in the action Revive, which Kulemak never starts.
- Core, `whole-index`: `SwapStream` swaps `_.index.bin` in one step, `HeldStream` and `UnfinishedRun` keep a journal for `Content.ggpk`. A finished run deletes unused `Folders/PoeRedux_N` files.
- `check-feature-spec-links`: `scripts/check.cs` now looks for the section of every feature in its `spec`, also after it is built. Who moves or renames a section changes `spec` too.
- App code, `update-notes`: `UpdateDialog` asks before an update, with the text from `ReleaseNotes.Of`. `UpdateNotesTests` has the proof for "You do not have to restore first": keep it in line with the backup format of the last release. The render id is `@notes`.
- Tests of the window have no UI thread, so two of its tasks can overlap there that never do in the app. `FindGameTests`, `ListsThatFitTests` and `FolderSearchTests` failed by chance because of that until they got `OneAtATime`; use it for a test where the order matters, and `OneAtATime.Do` for a click that starts a read.
- App code, `profiles`: "Profiles…" in the menu (`ProfilesDialog`, `ProfilesViewModel`, `Profile`, `ProfileFile`), saved per game in `settings.json`. An import goes through the patches of the catalog, which leave out what they do not accept. The render id is `@profiles`. Not tried: export and import between two PCs, and the file dialogs of Windows.
- App code, `recent-logs`: "Logs" in the menu (`LogsDialog`, `LogsViewModel`, `RunLog.Recent`). An action in `RunLog.Ending` promises to say how it ended, so every way out of it must call `RunLog.End`; without that it shows as "Not finished". The render id is `@logs`.
- App code, `check-now`: the menu "…" asks for a new version (`MainWindowViewModel.CheckVersionAsync`). `AnswerVersion` puts the answer before the question about replaced files, so that its buttons stay. On 2026-12-24 the project on GitHub had no release, so the app says that GitHub gave no answer.
- App code, `known-outdated`: `AppliedNotice` takes the answer of the version check, and `Notice.NeedsUpdate` shows the button "Update".
- Color Mods, `new-lines`: `LineMemory` keeps the keys of all lines a game was seen with, per game under `lines` in the settings. A profile does not have them. The render id is `@newlines`.
- Color Mods, `color-mods-danger-summary`: the tile counts the dangerous lines. A panel whose summary is too long before "not applied yet" gives a shorter one in `SettingsViewModel.ShortSummary`. The render id is `@dangerous`.
- App code, `checked-originals`: an original is compared with its hash before it is used (`BackupStore.ReadOriginal`), and a new archive is read back before the game changes (`BackupSession.Commit`). Apply stops on damage; Restore puts back the rest and lists the damaged files as lost.
- App code, `patched-elsewhere`: Apply adds a small file to the game's index that names the backup (`InstallMark`), and Restore changes it to "restored". `BackupStore.CheckMark` refuses a game whose backup is not in this Windows account, and asks when an older version left no mark.
- App code, `unknown-bytes`: bytes in PoE Redux's bundles that it did not write are damage, not a game update (`PatchRunner.Decide`). Apply stops; Restore puts the originals back and keeps the backup, and `BackupStore.IsDone` ends that.
- App code, `self-update`: `AppUpdater` downloads, checks and replaces the program; `GitHubUpdateChecker` names the project it trusts, and the links to releases and questions use it. Debug builds only open the page. The new program starts with `--updated` and waits until the old window has closed (`OneWindow.Open`, `takesOver`).
- App code, `read-only-file-guard`: `Preflight` stops at a read-only game file or `PoeRedux_N` bundle (`ReadOnlyFilesException`), and `MainWindowViewModel.ReadOnly.cs` clears it and runs again. A new command that starts a run must set `_again`. The render id is `@readonly`.
- App code, `quiet-status`: one place in the status bar for what helps now (`MainWindowViewModel.Offer`, `StatusOffer`), and Check, Delete and Copy report in the menu "…". A new kind of button there needs a value in `StatusOffer`. The render ids are `@menu` and `@wronggame`.
- App code, `quick-presets`: Balanced, Info Only and Custom above the patches (`MainWindowViewModel.Presets.cs`). `GameSettings.Own` keeps the patches for Custom. The render id is `@presets`. It closed `starter-set`.
- App code, `preset-summary`: each preset says what it shows and hides (`PresetCard`, made from the patch ids). A new patch needs its word in `PresetCard.Word`. The row of presets is now over the whole width.
- App code, `basic-mode`: Basic and Advanced (`MainWindowViewModel.Basic.cs`, `BasicView.axaml`, `ZoomSketch.cs`; `AppSettings.Mode`, saved as `uiMode`). A panel names what needs the player with `SettingsViewModel.Attention`. The render ids are `@basic` and `@basic-level`.
- App code, `known-installs`: step 2 of the setup marks installs that PoeRedux patched (`BackupStore.PatchedAmong`, `SetupInstall.IsPatched`, `SetupMarks`). The list beside the path keeps its own word "patched", which counts any backup.
- App code, `last-backup-check`: the menu says when the backup was last good (`LastBackupCheck`, `GameSettings.CheckOf`, saved as "checks"; `MainWindowViewModel.LastGood`). `Covers` compares the archives, so an Apply does not have to clear it.
- App code, `quick-apply`: `StartArguments` reads the command line, and any other argument than those it knows now ends with a message. `QuickApplyWindow` is the small window; the `--render` id `@quick` draws it. `Shortcut.cs` uses generated COM code, because the release is trimmed.
- App code, `last-applied-timestamp`: `BackupStore.LastApplied`, saved in the backup list as `lastAppliedUtc`, set in `RecordApply` and cleared in `RecordRestore`; the last line of the menu shows it. `@menu` draws it.
- App code, `paste-uniques`: Unique Items reads and writes a list of names (`NameList`, `UniqueItemsViewModel.Paste`, `NamesToCopy`). Only the view touches the clipboard, on a click. The render id is `@pastelist`.
- App code, `gold-style`: all colors are in `App.axaml`; `GoldStyleTests` fails for a color anywhere else and for text below 4.5 to 1. Add a new pair of text and ground to its table. "About PoeRedux…" (`AboutDialog`) has the credit and the license, and must stay. `MainWindow.FitBrand` hides the name beside the mark in a narrow window with an update. The render id is `@about`. Tests that open the window join the collection `SpokenTests.Window`: a second session of Avalonia in the process ends it. The owner still has to look at it on Windows.
- App code, `zoom-preview`: `ZoomSketch` is drawn in Basic and in the panel of Camera. The render id is `@zoom`; it also moves the slider with the arrow keys. The owner still has to compare it with the game at 1.2 and 2.4.
- App code, `see-progress`: `TaskbarProgress` in `Taskbar.cs` follows the progress of the view model, and `WindowsTaskbarButton` tells Windows. It uses generated COM code, because a trimmed build has none of .NET's own. `QuickApplyWindow` has one too and tells it the end itself. Open every dialog of `MainWindow` through `Asks`, or the red button stays while it is in front. The owner still has to look at it on Windows with the release exe: minimize during an Apply on a copy, then make one fail.
- App code, `first-setup`: a game that never had a file gets the setup, the game and then its file (`MainWindowViewModel.Setup.cs`, `SetupView`). `SetupPath` is only a candidate until Continue sets `GamePath`. The header shows the path with "Change" in place of the box and Browse. The render id is `@setup`, with an empty path; the other ids close the setup first.
- Planned: the rest of Part 21 of `requirements.md`, from `docs/design/ui-ux-design.md`.
- App code, `keep-together`: Effects and Particles offer to keep a folder in both lists, and a row says when the other patch still hides half of it (`FoldersViewModel.Pair`, `FolderSweepPatch.PartnerId`). The `--render` id `@kept` draws it. Merged into `main`.
- App code, `right-advice`: the status bar gives the next step that fits an error (`ErrorAdvice`, `MainWindowViewModel.ErrorNotice`). `apply-preflight` should use the same texts. Merged into `main`.
- App code, `delirium-own-switch`: only the Delirium patch changes its fog files (`Delirium.Files`, in `Excluded` of Effects and Particles). Merged into `main`.
- App code, `security-block`: errors 225 and 226, and access denied without a visible reason, name a security program as the cause or the possible cause (`ErrorAdvice`, `OodleCheck`). The `--render` id `@blocked` draws it. Merged into `main`.
- App code, `gone-choices`: Apply says when a kept folder or a colored line that was in the game is gone (`ChoiceMemory`, `IGameChoices`, `PatchPlan.Look`), and the panels show them first. The `--render` id `@gone` draws it. Merged into `main`.
- Everything before that is committed and pushed on branch `feature/backup-per-install`.
- App code, `undo-reset`: after Reset the button says "Undo reset" until another change (`SettingsViewModel.ResetText`, `CanReset`). Reset is off at the defaults.
- App code, `save-choices`: choices are saved 1.5 s after the last change (`MainWindowViewModel.SaveSoon`), `AppSettings.Save` writes only a change, and an unreadable settings file is kept until the player changes something (`AppSettings.WasUnreadable`).
- App code, `one-window`: a second start shows the open window and ends (`OneWindow`, `MainWindow.BringToFront`). The Debug option `--data <folder>` opens the app without the user's own settings (`Debugging/DataFolder.cs`). Merged into `main`.
- Release, `trusted-download`: the release lists the SHA-256 of its exe, and the README says how to check it.
- Harness, `game-check`: `scripts/game-check.cs` runs every patch and switch on a real game file without writing (`GameCheck`). `BackupStore.Peek` finds the originals without changing the backup. Exit code 1 is a failure, 2 means that not everything could be checked. Merged into `main`.
- App code, `missing-uniques`, MU-6 and MU-7: four uniques made Apply fail when selected. A unique whose model is not in the game is now left out (`UniqueCatalog.WithoutModel`), and a double slash in a model path is read as one. `game-check` passes on both games. Merged into `main`.
- App code, `apply-preflight`: before Apply and Restore, `Preflight` checks that the game file is free and the folder can be written (`BeforeOpening`), then in `PatchRunner.Run` that the bundles exist and there is room. Its errors keep Windows' error for the log.
- Harness, `play-check`: `docs/harness/play-check.md` is the list for one session in the game, in seven rounds. `scripts/check.cs` fails for a patch that is not in it.
- Harness, `speed-check`: `docs/harness/speed-check.md` says how to measure what each patch gains, in nine rounds. The owner measures; then replace "Nothing measured yet." there, and only then may the README name a gain. `scripts/check.cs` holds this.
- App code, `one-bad-patch`: a patch that throws in `Collect` is taken out of the plan (`PatchPlan.Drop`) and reported in `PatchResult.Failed`; the others are applied. `ErrorAdvice.IsOfPatch` decides which errors stop the run instead.
- App code, `full-result`: `Notice` holds the paragraph, a short text and the details (`Notice.Of`). `MainWindow.FitStatus` measures if the paragraph fits. New results should give their warnings as things to `Notice.Of`, not in one string.
- App code, `backup-check`: `BackupStore.MissingCount` tells at the start that archives are not there, and `BackupCheck.Run` compares every original. `BackupEntry.Missing` counts as lost, but the list keeps the name of the archive.
- App code, `find-bad-patch`: `PatchSearch` decides what to try next and is saved in `GameSettings.Search`; `MainWindowViewModel.Search.cs` runs the rounds as ordinary Apply and Restore, and `SearchBar` asks. The `--render` id `@find` draws it.
- App code, `cancel-apply`: `PatchRunner.Run` and `Restore` take a token that works until `BackupSession.Commit` has renamed the archive; `MainWindowViewModel.Cancel.cs` has the button and `StopRunAsync`, which closing the window uses. The `--render` id `@busy` draws it.
- App code, `backup-size`: `BackupStore.ArchiveBytes` counts what `DeleteFiles` deletes, by the same `HoldsOriginals`; the dialog and the tooltip of Delete backup show it.
- App code, `spoken-status`: names for all controls, `SpokenStatus` in the invisible `SpokenLine`, and F6 in `MainWindow.OnAreaKey`. `SpokenTests` opens the real window with `Avalonia.Headless`: a new control without a name fails there. Use its `Session` for other tests of the window; dispose it asynchronously, or the end takes a minute.
- `player-questions`: README section "Questions", opened from the menu … (`QuestionsPage`). The link goes to the repository of the releases, which has the section only after this is merged there.
- App code, `patient-files`: PoeRedux's own files are tried again while another program holds them (`BusyFile`): 2 s for the backup list, a new archive and `_.index.bin` (`SwapStream.Swap`), 0.3 s for the settings and for deleting. Two sessions built this at the same time; `BusyFile` was kept and `PatientFile` dropped. Merged into `main`.
- App code, `backup-repair`: a damaged `poeN.backup.json` is kept as `.damaged`; the store uses `.previous` (written by each save) or rebuilds entries from the archives with the hashes of their originals (`BackupEntry.Rebuilt`), which `BackupStore.ResolveRebuilt` checks against the game at the start of each run. The window asks before a Restore from a rebuilt list.
- App code, `partial-result`: Apply and the panels name the parts of a patch that found nothing (`PartReport`, `IPatchParts`, `SwitchPatch.LookForParts`). `game-check` fails for such a part. The `--render` id `@parts` draws it. Merged into `main`.
- App code, `effect-presets`: Effects and Particles offer Clean, Safe and Custom (`FolderSweepPatch.Choice`, `SafeKept`, `FoldersViewModel.Choose`). Safe is saved by name and with its folders. The `--render` id `@safe` draws it.
- App code, `applied-state`: `AppliedState` (in `GameSettings.Applied`, saved as "applied") remembers per install what the last Apply wrote; `PatchItemViewModel.Waits` and `MainWindowViewModel.ApplyHighlighted` show what waits. Restore clears it; files left patched clear it to null (no claim).
- App code, `folder-search`: the box of Effects, Particles and Microtransactions finds folders of the game (`GameFolders`, `FolderSource`, `FoldersViewModel.Search`). `RunAsync` waits for its read. The `--render` id `@search` draws it, and with a real game file prints how long the read took.
- App code, `hide-only`: Effects and Particles have a fourth choice that hides only a list of folders (`FolderSweepPatch.HidesOnly`, `Hidden`, `Listed`). `IPatchSettings.SettingsInUse` leaves out the list that waits, for `applied-state`. The `--render` id `@hideonly` draws it. Merged into `main`.
- App code, `clear-colors`: Color Mods has a second color set (`ModColorGroup.ClearColor`, `ColorSight`, `ColorModsViewModel.UseColors`). The `--render` id `@colors` draws it.
- App code, `bulk-select`: Color Mods and Unique Items switch all shown rows at once, with an undo (`BulkViewModel`, `BulkBar`). The `--render` id `@bulk` draws it and needs a real game file, which it only reads. Merged into `main`.
- App code, `why-off`: `ApplyTip`, `RestoreTip` and `DeleteTip` in `MainWindowViewModel` give the first reason a button is off; `OnPropertyChanged` raises them on every change. The buttons use `ToolTip.ShowOnDisabled` and `AutomationProperties.HelpText`.
- App code, `problem-report`: "Copy report" shows a text for an issue (`ProblemReport`, `RunLog.ForReport`, `ReportDialog`). The `--render` id `@report` draws it.
- App code, `open-once`: the lists of Color Mods, Unique Items and the icons share one opening of the game file (`GameLists`). A new panel with such a list sets `ReadsList` and `Reading`, and reads through `GameLists.ReadAsync`. The window asks for them inside `GameLists.Together`, so that the file opens once whatever its size. On branch `feature/open-once`.
- App code, `report-graphics`: the report names the renderer, the graphics card and the free space (`GameGraphics`). Tests read a made-up Documents folder, which `AppFolder.StayOut` sets. On branch `feature/report-graphics`.
- App code, `folder-names`: the lists of Effects, Particles and Microtransactions are in groups with plain names (`FolderNames`, `FolderGroupViewModel`). A new built-in folder needs a line in `FolderNames.cs`. The `--render` id `@groups` draws it. Merged into `main`.
- App code, `plain-notes`: `PatchNotes.For` returns a `PatchNote(Plain, Details)`; a loss in a plain text needs a source in a comment above it (`PlainNotesTests`). The details open with the `ToggleButton.details` style in `Theme.axaml`.
- App code, `fresh-icons`: the icon list is read again when the game file changed (`IconCatalog.LoadAsync`), also when the user comes back to the window (`SettingsViewModel.LookAgain`). The old icons stay until the new ones are read. On branch `feature/fresh-icons`.
- App code, `named-file`: "Problem in the game?" first asks for the game's error (`GameError`, `MainWindowViewModel.GameError.cs`, the first bar in `SearchBar`). Each Apply saves which patches changed each file in `poeN.patched-by.json` (`BackupStore.SavePatches`, `PatchesOf`). The `--render` id `@gameerror` draws it.
- App code, `settings-recovery`: damaged settings are told once per start (`MainWindowViewModel.TellSettingsLoss`), and a log named `settings` lists values that are not valid. New options must be read with `SavedValue`, so that the log names them. A game file that the search fills in no longer counts as a change by the player, so it does not replace a settings file that could not be read. The `--render` id `@settings` draws the notice.
- App code, `two-languages`: every text of the window is a `Phrase` (`T(...)`, `{l:T ...}`), and `Vietnamese.cs` has the Vietnamese. `MainWindowViewModel.Language.cs` changes it. The program's culture stays en-US. `POEREDUX_RENDER_LANGUAGE=vi` draws the `--render` states in Vietnamese, and `@language` changes it in the open window.
- App code, `lists-that-fit`: built-in folders that the game does not have are in the group "Not in this game" (`FoldersViewModel.Missing`, `PatchFolders.Missing`, `ChoiceMemory.IsAbsent`). The panel never reads the game unasked. The `--render` id `@fit` draws it and needs a real game file, which it only reads. Merged into `main`.
- App code, `copy-to-other-game`: the menu "…" copies choices to the other game (`ChoiceCopy`, `MainWindowViewModel.Copy.cs`). A new patch with options needs a place in `ChoiceCopy.WithOptions` or in the list of `CopyChoicesTests`. The `--render` id `@copy` draws it. Merged into `main`.
- App code, `try-first`: `PatchRunner.Try` is `Run` with `trying`, which returns before the first write (and skips the bundle staging in `PrepareObjects`). It needs `BackupStore.OpenToTry`, which reads like `Open` but never saves or sets a list aside. A step added to `Run` before `BeginSession` must not write.
- App code, `recent-installs`: the arrow beside "Change" lists installs (`KnownInstalls`, `MainWindowViewModel.Installs.cs`, `GameSettings.Recent`). The `--render` id `@recent` draws it. Two of about 30 drawings with `@recent` were complete but did not exit; the cause was not found, and `dotnet-stack` was ready but it did not happen again. Not seen without `@recent`. Merged into `main`.
- App code, `one-unique-icon`: `UniqueItems.Icon` is the icon for all, `OwnIcons` those picked by hand, also when equal. The `--render` id `@uniqueicon` draws it and needs a real game file. An exception in a drawing leaves the process running. Merged into `main`.
- Tests, `fix/tests-stay-out`: on 2026-12-23 at 20:54 a test run overwrote the owner's real `settings.json` and left a log there. `AppFolder.StayOut` now moves settings, logs, backups and the lock to a temporary folder before any test, and refuses the real one. The exact test was not found; it was probably an unfinished one. Merged into `main`.
- App code, `large-backup-confirm`: `PatchRunner.Run` calls `Preflight.ConfirmBackup` after all other checks and right before the first write. The run waits on its own thread while the window asks (`MainWindowViewModel.LargeBackup.cs`), and the game file stays open meanwhile. The render id is `@largebackup`. Merged into `main`.

## In progress

- `two-languages`: built and tested. Open: a Vietnamese speaker reads every text in `Vietnamese.cs` before a release, and the release exe on a Vietnamese Windows starts in Vietnamese.

- `main` and the shared branch are one again. A new text from `main` needs `T(...)` and its Vietnamese; the test finds only marked texts, so look through the diff by hand. A name in `FolderNames` needs Vietnamese too, or a place in `SameWords`.
- `./init.sh --render` draws the setup, Basic and Advanced in both languages at 1000×540 and 1120×740 (the render id `@windows`). On macOS the accents on Vietnamese capitals are cut off ("Ap dụng"). Look on Windows, which has Segoe UI, before changing anything.
- `--render` needs a screen that is on. On a sleeping Mac it stops with "RenderTimer -6661". Each `@` state changes the window, so draw states that follow `@busy` in a run of their own.

## Known faults

- Twice on 2026-12-25, a trimmed test build of `quick-apply` merged with `main` closed its window but its process stayed (more than 5 s; one was still there minutes later). Neither had run an Apply. It did not come back in 48 starts, half of them of `main` alone, so the cause is not known. Once more the same day, in a Debug build: a shortcut was made from the menu by UI automation, and 10 s after the window was closed the process still ran. It did not come back in 15 more starts, of which some did not reach the menu entry. While such a process stays, a new start may only say that PoeRedux does not answer.
- A file just written was sometimes in use on Windows: the backup list, and `settings.json.tmp`, each stopped a test once on 2026-12-23. `BusyFile` now tries again: 2 s in a run, 0.3 s for the settings and for deleting. The cause is still not known: leftover timers and checks of the tests were measured and ruled out, and a virus scanner is a guess. If a file of a run stays in use for longer, the run stops as before, and the error names it.
- After a version without `patched-elsewhere` patched a restored game, another Windows account is not warned.

## Not checked

- `quick-apply` after a real game update, and on PoE 2. On a copy of the real PoE 1 the shortcut worked on 2026-12-25.
- `gold-style`: the owner looks at the window on Windows, in both languages. Then take a new `Images/window.png` for the README there: it still shows the old look, and needs a real game file.
- `read-only-file-guard` on Windows with a copy of a real install: the attribute on `_.index.bin`, then on a `PoeRedux_N.bundle.bin`.
- `quick-presets`: the owner applies Balanced and looks at it in the game.
- `basic-mode` on Windows: the slider with the mouse and the arrow keys, and the cards with a screen reader.
- `quiet-status` on Windows, and with a screen reader.
- **`self-update` with a real release.** It needs two published releases of the fork: install the first by hand, then click Update. GitHub runs the test that replaces a running program on Windows, but not with the real exe.
- `new-lines`: a real league update. Open Color Mods before it and again after it; only the added lines should be marked "New".
- `recent-installs` by hand: switch between two real installs with the list.
- `spoken-status` with Narrator: does it read each name, and the result of an Apply on a copy?
- `whole-index` on a copy of a real install of each kind: Apply and Restore, then end the process during "Saving index…" and look for **Repair the game**. Then start the game. No real power cut was tried.
- `copy-to-other-game` by hand: copy, switch to the other game, undo from the menu.
- `corpse-boss-revive` in a game: Kulemak in PoE 2 with only Corpses on, and a boss that returns in PoE 1. Also that ordinary bodies still vanish.
- `cancel-apply` on a real game: Cancel must answer within 2 seconds, also while the index is read. And close the window during an Apply: it asks, stops and closes.
- `folder-names` by hand: open and close groups. Names for the folders that show only a path need someone who sees the effect in the game.
- `leave-clean` with a copy of a real install, and with the release exe.
- `find-bad-patch` in a real game: play one search to the end, with any patch as the "bad" one.
- `fresh-icons` with a real update: leave the app open with Monster Icons shown, let the game update, come back to the window. Also how long the second read takes after an Apply, and how the picker shows an icon that is gone: `--render` on macOS does not draw the open picker.
- `hide-only` in a game: hide one skill in Effects and Particles, such as `metadata/effects/spells/shock_nova`, and look that it is gone and nothing else is. Only then can it become a ready-made entry (HO-6).
- `clear-colors` in a game, and by a player with color blindness.
- `launcher-loop` on a copy of a real install: apply and verify twice, and once with a real game update in between. Not known: whether a launcher that repairs the game always leaves the names and sizes of the bundles alone.
- `named-file` with a real error of the game, and how long an Apply takes to save its record on a real install.
- `open-once` in the real window: with Color Mods open, apply, go to another panel and back. The lines must stay the whole time.
- `problem-report` by hand: Copy, and the button that opens the issue page.
- `report-graphics` with a PoE 1 settings file that has the line `renderer_type`, and with DirectX 11 and Vulkan in either game.
- `backup-check` with a copy of a real backup: how long it takes, and that Stop answers at once.
- `bulk-select` in the real window: click "Move to…" and choose a group. The menu must close.
- `undone-on-purpose` on a copy of a real install: apply, verify in the launcher, start PoeRedux, "Leave it". The notice must be gone at the next start.
- `folder-search` with PoE 1, and by hand in the window.
- `effect-presets` in a game: with Safe in Effects and Particles, volatiles, stormcaller runes, elemental circles and chaos projectiles must be visible. Also whether it is still clearly faster than no patch.
- `partial-result` after an Apply on a real install. `game-check` ran it on both games without writing. How much longer an Apply takes was not measured.
- `gone-choices` with a real update: apply, let the game update, apply again. Also whether Apply takes noticeably longer: it now looks into the kept folders and at the keys of all stat descriptions.
- `one-window` with the release exe: start it twice, also during an Apply on a copy of a game. The run must go on.
- Hide of the Vendigo in PoE 1: drop it with Unique Items on. Its model must look right, and its name and icon must show.
- `one-bad-patch` on PoE 2 and on a real `Content.ggpk`. On PoE 1 from Steam it was tried on a partial copy.
- `delirium-own-switch` in a game: with only Effects on, enter a Delirium mirror. The fog must be there. With Delirium on too, it must be gone.
- `security-block` with a real security program. The tests deny access with file permissions.
- `keep-together` in a game: keep a boss folder in Effects with the box on, then look at the boss. The count of particles in the built-in folders is done for PoE 2 and open for PoE 1.
- `unknown-bytes` with a real index. In the tests the real Oodle did not open a half-written index file, so the test builds one that opens.
- **`patched-elsewhere`: whether PoE 1 starts with the extra file `metadata/poeredux/install.ot` in the index.** Every Apply adds it now. The standalone PoE 2 does (2026-12-23). Also with two Windows accounts on a copy of a game.
- `checked-originals` on a real install: change a byte in a copy of the backup, then Restore on a copy of the game.
- `window-position-remember` on Windows with two monitors at 100 and 150 percent: close on each, normal, maximized and minimized, and open again. Then with the second one unplugged.
- `small-screens` on Windows at 1366x768 and 125%: the title bar and Apply must both be visible. Also the saved size, also after maximizing.
- The first line of a log written by the release exe: it must say v1.2.4.
- `safe-release`: `check.yml` runs on GitHub, but `release.yml` never ran. It needs a tag in a test repository.
- `start-check` on a Windows without the Visual C++ runtime, such as Windows Sandbox.
- **`wrong-game` with a real file of each game: do this first.** With the right game chosen, Apply must be on.
- `find-game` on a PC with Steam, Epic or the standalone client. The places it looks in are known from other sources, listed in `requirements.md`.
- `backup-per-install` with Steam and standalone on one PC. The owner will have to test it.
- `lost-backup-guard` on a real install: Delete backup, Apply, verify in the launcher, Apply.
- `missing-uniques` on a real install, with a made-up name in the settings.
- `reapply-notice` on a real install. The owner will test it.
- All 18 patches, and Apply and Restore on a real install: they stay `unverified` until the owner walks through `docs/harness/play-check.md`, PoE 2 first. Seen in PoE 2 on 2026-12-23, outside the rounds: Camera, Minimap, Monster Life Bars and Screen Filters. The owner also reported the eleven patches of rounds 1 and 2 as right that day, but on a game that an earlier version had patched at 09:45, with other patches on too. On 2026-12-24 a later build, most likely a8bdcf8, applied 17 patches at once to that game (all but Black Screen, with no unique selected), and the game started the next day. What the patches look like there is not reported yet. Next: ask the owner what they see, then Restore on a real install, which nobody has tried with a later build.
- On Windows with the real Oodle, all 187 tests passed at c1580fc. See the newest run of `check.yml`.
- A real `Content.ggpk`. The tests use a small generated one, and cannot tell whether the game accepts a patched one. PoE 2 does (2026-12-23); PoE 1 is open.
- The release exe was built but not started: that needs Windows.
- `init.sh` and `cleanup.sh` were run on macOS only, not in Git Bash or on Linux.
- `save-choices` with the real app: end it in the Task Manager 3 seconds after a change. Use a copy of `%LOCALAPPDATA%\PoeRedux`, never the real one.
- `settings-recovery` in the release exe: damage a copy of `settings.json`, start the app, and read the notice and the log. Never use the real folder.
- `undo-reset`: the Undo reset state was not drawn by `--render` or clicked in a real window.
- `trusted-download`: `release.yml` with a tag in a test repository, and what SmartScreen really shows.
- `apply-preflight` with the real game running, for `_.index.bin` and `Content.ggpk`: does the game hold its file so that the first check fires?
- `backup-repair` on a real install: damage a copy of the list, then Restore on a copy of the game.

## Next

1. Follow "Build order" in `docs/product/requirements.md`. It starts with a test on Windows by the owner.
2. Look at the newest run of `check.yml` on GitHub. It is the test with the real Oodle, and it must pass before a release.
3. Approve or change the priorities in `docs/product/roadmap.md`, and settle whether it is for this fork or for upstream. The `planned` features are proposals.
4. Next tests: patch transforms on short samples.

## Good to know

- The update check asks for releases of `runninghorseq/FugaPoeRedux` (`GitHubUpdateChecker.Owner`). The project moved there from `halequang` (seen on 2026-12-23). GitHub redirects the old address, but `FileOf` accepts only links with the name of the owner, so a move needs a new constant.
