# Evaluator rubric

For reviewing a change, best by an agent or person who did not write it. Read the diff and run the checks yourself; do not rely on the author's summary.

## Gates

Any failure means **reject**, whatever the scores.

1. `./init.sh` passes, with `--render` for UI changes and `--publish` for changes to packages, project files, JSON or reflection.
2. No invariant or safety rule in AGENTS.md is broken.
3. No feature is marked `passing` on evidence that does not cover its whole `verify` field.
4. A change to `PatchRunner`, `PatchIndex`, `PatchArchive` or `BackupManager` has a test that fails without it, where the tests can reach it, and was tried on a copy of a game install, with Apply, Apply again and Restore, or the author says plainly that it was not. If it was not, the best verdict is **revise**.

## Scores

| | 0 | 1 | 2 |
|---|---|---|---|
| Correctness | Fails a normal case | Works, but an edge case is open: the other game, a missing file, a second Apply | Edge cases handled or ruled out with a reason |
| Evidence | Claimed only | Automatic checks only, where the game or Windows was needed | Everything claimed was observed, with date and game |
| Recovery | Can lose an original | Safe, but a failure leaves the user without a message | Safe, and the failure is reported and logged |
| Scope | Unrelated changes | Small extras | Only what was asked |
| Clarity | Next reader cannot follow | Readable, but docs lag | Code, README and the file in `docs/features` agree |

**Accept**: 8 or more, with no 0. **Revise**: anything else that passes the gates.

## Report

Give the verdict, the five scores, then the findings, worst first. Each finding names the file and line, an input or state that triggers it, and what goes wrong. List what you did not check.
