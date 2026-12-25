# Requirements

Features that close gaps in how the app works today: six about backups and runs, six about [choosing, a new league and leaving](parts/02-choosing-patches-a-new-league-and-leaving.md), six about [patches that cannot do their job](parts/03-when-a-patch-cannot-do-its-job.md), six [around the game file](parts/04-around-the-game-file.md), and five about [getting the app and understanding it](parts/05-getting-the-app-and-understanding-it.md). A [last part](parts/06-the-roadmaps-next-features-in-detail.md) gives rules to four features of the roadmap. What players asked for is in [Part 7](parts/07-what-players-asked-for.md), and four gaps in the window and its options are in [Part 8](parts/08-seeing-it-reaching-it-and-doing-it-once.md). [Part 9](parts/09-after-an-update-and-when-something-goes-wrong.md) is about game updates and finding faults, and [Part 10](parts/10-originals-that-can-be-trusted.md) about two ways to lose originals without a word. [Part 11](parts/11-the-routine-after-each-update.md) is about the routine after each update. [Part 13](parts/13-a-kept-effect-that-is-still-hidden.md) is about kept effects that stay half hidden. What to build first, from all of them, is in [Build order](#build-order). The [roadmap](roadmap.md) starts from what users ask for; this starts from what the app does, checked on 2026-12-22 by running the real code on generated installs or by reading it. Nobody has reported these gaps in the upstream issues that were read, so how often they happen is unknown. [Part 12](parts/12-when-writing-the-game-stops-half-way.md) has two about a run that stops while the game is written, and [Part 14](parts/14-what-a-real-install-showed.md) has four from reading a real PoE 2 install. [Part 15](parts/15-knowing-before-it-matters.md) has five about finding a problem before it costs something. [Part 16](parts/16-what-players-see-in-the-game.md) has three about what players see in the game. [Part 17](parts/17-what-players-look-for-and-proof-that-it-works.md) has two: what they look for, and one session to prove the patches. [Part 18](parts/18-more-speed-with-a-number.md) has two about the frame rate. [Part 19](parts/19-names-instead-of-paths-and-less-in-each-others-way.md) has three: names for kept folders, fewer merge conflicts, and less waiting. [Part 20](parts/20-the-app-updates-itself.md) lets the app update itself. [Part 21](parts/21-the-new-design.md) turns the new design into features. Its logs, and what to do when the game crashes, are in [logs-and-crashes.md](logs-and-crashes.md).

Rules are numbered so that tests can name them. "Install" means one game file: a `Content.ggpk` or an `_.index.bin`.

## Parts

The rules of each feature. A new part is a new file. Not every feature is here: `spec` in its file in [docs/features](../features/README.md) says where its rules are.

- [Part 1: backups and runs](parts/01-backups-and-runs.md)
- [Part 2: choosing patches, a new league, and leaving](parts/02-choosing-patches-a-new-league-and-leaving.md)
- [Part 3: when a patch cannot do its job](parts/03-when-a-patch-cannot-do-its-job.md)
- [Part 4: around the game file](parts/04-around-the-game-file.md)
- [Part 5: getting the app, and understanding it](parts/05-getting-the-app-and-understanding-it.md)
- [Part 6: the roadmap's next features in detail](parts/06-the-roadmaps-next-features-in-detail.md)
- [Part 7: what players asked for](parts/07-what-players-asked-for.md)
- [Part 8: seeing it, reaching it, and doing it once](parts/08-seeing-it-reaching-it-and-doing-it-once.md)
- [Part 9: after an update, and when something goes wrong](parts/09-after-an-update-and-when-something-goes-wrong.md)
- [Part 10: originals that can be trusted](parts/10-originals-that-can-be-trusted.md)
- [Part 11: the routine after each update](parts/11-the-routine-after-each-update.md)
- [Part 12: when writing the game stops half way](parts/12-when-writing-the-game-stops-half-way.md)
- [Part 13: a kept effect that is still hidden](parts/13-a-kept-effect-that-is-still-hidden.md)
- [Part 14: what a real install showed](parts/14-what-a-real-install-showed.md)
- [Part 15: knowing before it matters](parts/15-knowing-before-it-matters.md)
- [Part 16: what players see in the game](parts/16-what-players-see-in-the-game.md)
- [Part 17: what players look for, and proof that it works](parts/17-what-players-look-for-and-proof-that-it-works.md)
- [Part 18: more speed, with a number](parts/18-more-speed-with-a-number.md)
- [Part 19: names instead of paths, and less in each other's way](parts/19-names-instead-of-paths-and-less-in-each-others-way.md)
- [Part 20: the app updates itself](parts/20-the-app-updates-itself.md)
- [Part 21: the new design](parts/21-the-new-design.md)
- [Part 22: from the list of 2026-12-23](parts/22-from-the-list-of-2026-12-23.md)
- [Part 30: multi-monitor position](parts/30-multi-monitor-position.md)
- [Part 31: last-applied timestamp](parts/31-last-applied-timestamp.md)
- [Part 32: dangerous-mod summary, large-backup confirm, spec-link check, and OS language detect](parts/32-small-additions.md)

## Build order

One list for all parts and the [roadmap](roadmap.md), written on 2026-12-22. It is a proposal, and the owner decides. Features that are not in it wait until someone asks for them.

| | What | Why now |
|---|---|---|
| 1 | **Test the branch on Windows** with copies of real installs, with the list of `play-check` | Only the tests have run there, on GitHub. Start with `wrong-game`: with a real file of each game, Apply must be available |
| 2 | `trusted-download`, `game-check` | Before the next release. `start-check` is built and needs a try on a clean Windows, `small-screens` on a small one, and `safe-release` in a test repository |
| 3 | `find-game`: built, needs a look on a PC with each launcher | The most reported problem: #10, #14, #32, #42 |
| 4 | `keep-together`: built, needs the count for PoE 1 and a look in the game. `delirium-own-switch`: built, needs a look in the game. `effect-presets`: built, needs a look in the game. `corpse-boss-revive`: built, needs the fight with Kulemak. `gone-choices`: built, needs a real game update | Players die to what they cannot see: #71, #74. The first three change the same lists. `effect-presets` and `corpse-boss-revive` need the owner to play: the test for `corpse-boss-revive` is in its section |
| 5 | `right-advice` and `security-block`: built. Then `apply-preflight` | Errors that do not say what to do. They share their texts, and a rule with `one-bad-patch` |
| 6 | `undo-reset`, then `save-choices` | In this order: once choices are saved at once, a wrong Reset is too |
| 7 | `one-window`: built | Small, and `quick-apply` needs it |
| 8 | `self-update`: built, needs two published releases of the fork | Every later fix reaches players with one click |
| 9 | [Part 21](parts/21-the-new-design.md), from `two-languages` on | The owner wants the new design. Release what is built first: this changes every part of the window |

## For every feature here

- Nothing is sent over the network. The only exception is `self-update`, which asks GitHub for releases and downloads them.
- Everything works for `_.index.bin` and `Content.ggpk`, or the app says that it does not.
- A failure at any moment leaves the originals recoverable. Each new step in Apply or Restore gets a crash test.
- Settings and backups from 1.2.4 keep working.
- Messages say what happened and what to do next, in one or two sentences.

## Questions for the owner

1. Do players in your group use both Steam and the standalone client? It does not change the order, but it decides whether to warn users before the fix is out.
2. ~~May the backup format change in a way that older versions cannot read?~~ Not needed: see `backup-per-install`.
3. Is Delete backup used for anything but freeing space?
4. ~~Which patches belong in the `starter-set`?~~ Balanced took its place, and the owner chose its patches on 2026-12-23.
5. In `one-bad-patch`, is it right that the failed patch goes out of the game while the others are applied? The other choice is to stop everything, as today.
6. Have players in your group patched one game while the other was selected? If so, `wrong-game` needs a warning in the release notes too.
7. Does anyone in your group play in a language other than English, or have trouble telling the mod colors apart? Without a yes, `own-language` can wait.
8. Who publishes the next release: this fork, or upstream after a pull request? `safe-release` and `trusted-download` depend on it.
9. ~~Should Effects leave the Delirium fog alone, so that only the Delirium switch removes it?~~ Yes, the owner decided on 2026-12-23.
10. May a developer read the backup list of a real install, without changing it, to check the matches of `recover-originals`?
11. Only if `ground-dangers` is built: should "Show dangerous ground" be on for players who already use Effects? Recommended: they see more after the update, but the ground they could not see can kill them. It would be an exception to EP-9.
12. Who plays the session of `play-check`, and for which game first? Recommended: PoE 2, because the open questions of Parts 14, 16 and 17 are about it.
