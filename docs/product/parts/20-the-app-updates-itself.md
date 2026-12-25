# Part 20: the app updates itself

### `self-update`: one click to the new version

**As** a player, **I want** the app to bring itself up to date, **so that** I do not have to find, download and replace a file after each release.

**Rules**
- **SU-1** At the start the app asks GitHub for the newest release of `runninghorseq/FugaPoeRedux`. If it is newer, the "Update" button shows. Drafts and pre-releases do not count.
- **SU-2** The app installs only the file that `release.yml` makes: with that name, from that project, and with a SHA-256 from GitHub. For anything else, the button opens the page of the release, as before.
- **SU-3** The download goes next to the program and is compared with the hash. A wrong one is deleted, and the program is not touched.
- **SU-4** Nothing is downloaded or changed before the player says yes. The question names the size, and says that choices and backups stay.
- **SU-5** The new program takes the name of the old one, so that shortcuts work. The old one is kept until the new one has started. If the new one cannot be put in place or started, the old one is put back.
- **SU-6** It is not possible during an Apply or Restore. The choices and the window size are saved before the new program starts. Closing the window during a download is allowed and changes nothing.
- **SU-7** After a failure the app says why, still works, and opens the page of the release.
- **SU-8** The new program waits until the old one has closed. Without this, the rule of `one-window` would close both: the new one would show the old window and end.

**Accepted when** *given* version 1.2.5 on Windows and a published 1.2.6, *when* the player clicks Update and says yes, *then* 1.2.6 runs with the same choices, and the old file is gone.

**Decided** by the owner on 2026-12-23: updates come from the fork and not from upstream, whose releases do not have its changes.

**Built** on 2026-12-23, and not yet tried with a real release. Know this:
- The first version with this feature must be downloaded by hand. The upstream app does not lead to the fork.
- The hash finds a damaged download. It does not protect against someone who can publish releases of the fork: they decide what every player's app installs. Protect that GitHub account with two-factor login.
- If a new version starts but then crashes, the player has to download the version before by hand.
- Between two renames the program has no file under its own name. A power cut in that moment leaves only `PoeRedux.exe.old`.

**Relation.** `update-notes` can put the text of the release into the question of SU-4. `trusted-download` is about the first download.
