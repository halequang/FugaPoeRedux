# Session handoff

What is in progress, what comes next and what belongs to no single feature. What is built, how it works and what nobody checked yet is in [docs/features](docs/features/README.md), as `evidence`, `notes` and `open`. Keep it short: git has the history.

## In progress

- `two-languages`: built and tested. Open is in its file.

## Next

1. Follow "Build order" in `docs/product/requirements.md`. It starts with a test on Windows by the owner: first `docs/harness/windows-check.md` on a copy of a game, then rounds 3 to 7 of `docs/harness/play-check.md`.
2. Look at the newest run of `check.yml` on GitHub. It is the test with the real Oodle, and it must pass before a release.
3. Approve or change the priorities in `docs/product/roadmap.md`, and settle whether it is for this fork or for upstream. The `planned` features are proposals.
4. All open checks: `grep -h '"open"' docs/features/*.json`.

## Not checked

- All 18 patches, and Apply and Restore on a real install: they stay `unverified` until the owner walks through `docs/harness/play-check.md`, PoE 2 first. Seen in PoE 2 on 2026-12-23, outside the rounds: Camera, Minimap, Monster Life Bars and Screen Filters. The owner also reported the eleven patches of rounds 1 and 2 as right that day, but on a game that an earlier version had patched at 09:45, with other patches on too. On 2026-12-24 a later build, most likely a8bdcf8, applied 17 patches at once to that game (all but Black Screen, with no unique selected), and the game started the next day. What the patches look like there is not reported yet. Next: ask the owner what they see, then Restore on a real install, which nobody has tried with a later build.
- A real `Content.ggpk`. The tests use a small generated one, and cannot tell whether the game accepts a patched one. PoE 2 does (2026-12-23); PoE 1 is open.

## Known faults

- Twice on 2026-12-25, a trimmed test build of `quick-apply` merged with `main` closed its window but its process stayed (more than 5 s; one was still there minutes later). Neither had run an Apply. It did not come back in 48 starts, half of them of `main` alone, so the cause is not known. Once more the same day, in a Debug build: a shortcut was made from the menu by UI automation, and 10 s after the window was closed the process still ran. It did not come back in 15 more starts, of which some did not reach the menu entry. On 2026-12-26 it did not come back in 1,666 rounds on the Windows machines of GitHub, where every process ended within half a second: the release exe closed at once, after a while, with a game file, during a second start, and after UI automation had read the window, opened the menu or made the shortcut; the last two also in a Debug build. Those machines are not a desktop PC: a graphics driver, for example, was not tested. Since `ends-when-closed` such a process ends itself after 10 seconds and leaves a log named `stayed`: look at that first. If it stays longer, run `dotnet-stack report -p <process id>` before ending it. While such a process stays, a new start may only say that PoeRedux does not answer.
- A file just written was sometimes in use on Windows: the backup list, and `settings.json.tmp`, each stopped a test once on 2026-12-23. `BusyFile` now tries again: 2 s in a run, 0.3 s for the settings and for deleting. The cause is still not known: leftover timers and checks of the tests were measured and ruled out, and a virus scanner is a guess. If a file of a run stays in use for longer, the run stops as before, and the error names it.

## Good to know

- Tests of the window have no UI thread, so two of its tasks can overlap there that never do in the app. `FindGameTests`, `ListsThatFitTests`, `FolderSearchTests`, `QuickApplyTests` and `OpenOnceTests` failed by chance because of that until they got `OneAtATime`; use it for a test where the order matters, and `OneAtATime.Do` for a click that starts a read.
- Tests, `fix/tests-stay-out`: on 2026-12-23 at 20:54 a test run overwrote the owner's real `settings.json` and left a log there. `AppFolder.StayOut` now moves settings, logs, backups and the lock to a temporary folder before any test, and refuses the real one. The exact test was not found; it was probably an unfinished one.
- A new text needs `T(...)` and its Vietnamese; the test finds only marked texts, so look through the diff by hand. A name in `FolderNames` needs Vietnamese too, or a place in `SameWords`.
- `./init.sh --render` draws the setup, Basic and Advanced in both languages at 1000×540 and 1120×740 (the render id `@windows`). On macOS the accents on Vietnamese capitals are cut off ("Ap dụng"). Look on Windows, which has Segoe UI, before changing anything.
- `--render` needs a screen that is on. On a sleeping Mac it stops with "RenderTimer -6661". Each `@` state changes the window, so draw states that follow `@busy` in a run of their own.
- The update check asks for releases of `runninghorseq/FugaPoeRedux` (`GitHubUpdateChecker.Owner`). The project moved there from `halequang` (seen on 2026-12-23). GitHub redirects the old address, but `FileOf` accepts only links with the name of the owner, so a move needs a new constant.
