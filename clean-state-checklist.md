# Clean state checklist

Go through this before you end a session. Report anything you could not tick, and do not hide it.

- [ ] `./init.sh` passes. Add `--render` after UI changes and `--publish` after changes to packages, project files, JSON or reflection.
- [ ] Before a release: `dotnet run scripts/game-check.cs -- <game file>` ends with "All checks passed." on a real file of each game, or the handoff says what failed.
- [ ] You looked at the PNGs if you ran `--render`.
- [ ] `scripts/cleanup.sh` shows no debug leftovers, no whitespace errors and no file you cannot explain.
- [ ] `docs/features`: nothing is `in_progress` unless the handoff says where it stopped, and every new `passing` has evidence.
- [ ] A change you could not check in the game is `unverified`, and `open` in the file of the feature says what is missing.
- [ ] README, `PatchNotes.cs` and AGENTS.md match the new behavior.
- [ ] `docs/harness/quality-document.md` is updated if a grade changed.
- [ ] `session-handoff.md` says what is in progress and what comes next, and does not tell again what is built. A change that players notice has its file in `docs/changes`.
- [ ] No game files, backups, logs or personal paths are in the diff.
- [ ] Changes are committed only if the user asked. Otherwise the handoff lists them.
