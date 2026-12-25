# Part 22: from the list of 2026-12-23

Another tool wrote 36 ideas on 2026-12-23. One was built and three were there already. The good ones of the others are in [window-additions.md](../window-additions.md), which also says why the rest was left out.

### `read-only-file-guard`: built

Its rules, RO-1 and RO-2, are after [`apply-preflight`](06-the-roadmaps-next-features-in-detail.md#apply-preflight-check-before-writing), whose first check it is.

### `steam-library-vdf-parser`: find PoE in any custom Steam library folder

Closed on 2026-12-23: [`find-game`](06-the-roadmaps-next-features-in-detail.md#find-game-fill-in-the-game-file) already does it. It reads every library in `libraryfolders.vdf`, and `FindGameTests` has a second library, a broken list and a missing one.

### `epic-manifest-finder`: find PoE in custom Epic Games Store folders

Closed on 2026-12-23: [`find-game`](06-the-roadmaps-next-features-in-detail.md#find-game-fill-in-the-game-file) already does it. It reads Epic's `.item` files, and `FindGameTests` has installs of both games, broken files and a PC without Epic.

### `release-sha256-checksums`: publish SHA-256 checksums with every release

Closed on 2026-12-23: [`trusted-download`](05-getting-the-app-and-understanding-it.md#trusted-download-know-that-the-file-is-the-real-one) already does it. `release.yml` adds the `.sha256` file and puts the hash in the notes. There is no `certutil` command: the README has one for PowerShell, and the notes point to it.
