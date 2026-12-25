# Part 14: what a real install showed

Four features from one real PoE 2 install, patched by an older version and read on 2026-12-23 without writing to it. The numbers are in [poe2-archive.md](../../analysis/poe2-archive.md) and [poe2-patched-files.md](../../analysis/poe2-patched-files.md). It is one install of one player, so it shows that a gap exists, not how common it is.

| Moment | What happens today | How it was found | Feature |
|---|---|---|---|
| Effects is on and Delirium is off | The Delirium fog is stripped anyway: Effects also changes all four `.ao` files of the Delirium patch. Its sounds and its ash attachment stay | Measured | `delirium-own-switch` |
| A security program blocks a file | Windows says "Access is denied" and does not name the program. The app says "Close the game and retry", or to download PoeRedux again | Read. The Windows error was seen with a test program that uses the app's code, not with the app | `security-block` |
| The game was patched by an older version | The app cannot say which patches are in it | Measured: five patches could be told from the files | `tell-patches` |
| The backup is lost | The only way back is to verify the game files, although originals are still in the game's own bundles | Measured: 13,404 of 20,248 had one clear original | `recover-originals` |

| | Feature | Size |
|---|---|---|
| **Built** | `delirium-own-switch` | S |
| **Next** | `security-block` | S |
| **Later** | `tell-patches` | M |
| **Later** | `recover-originals` | L |

### `delirium-own-switch`: the Delirium switch decides about the fog

**As** a player who left Delirium off, **I want** to see its fog, **so that** the switch means what it says.

**Rules**
- **DO-1** The files that the Delirium patch changes belong to it alone. Effects and Particles leave them as they are, whatever their lists say.
- **DO-2** The paths are in one place in the code, and all three patches use it.
- **DO-3** With Delirium on, the fog files are the same whether Effects and Particles are on or off.
- **DO-4** Black Screen still changes them: it hides everything on purpose.
- **DO-5** The description of Effects says that Delirium fog has its own patch.
- **DO-6** The release notes say that players with only Effects on will see the fog again, and which switch removes it.

**Accepted when**
- *Given* Effects and Particles on and Delirium off, *when* applied, *then* the five Delirium files hold their originals.
- *Given* a game patched by an older version with Effects only, *when* applied again, *then* these files get their originals back.
- *Given* all three on, *then* the five files are byte for byte what Delirium alone makes.
- All of these for both games.

**Check first.** The owner looks in PoE 2 whether the fog shows something a player needs, such as where the encounter ends. If it does, this goes up to **Now**. If players prefer it gone, do DO-5 only and say in the Delirium row that Effects already removes most of it.

**Built** on 2026-12-23, after the owner decided that the fog comes back for players who have Effects on and Delirium off. Not yet tried in a game. Choices made while building it:
- The paths are in `Delirium.Files`. There are six: five in the PoE 2 install that was read, and `fogattachment_debug.ao`, which it did not have. A missing file is skipped.
- Only these files are left alone. Other effects in the same folders still follow the lists of Effects and Particles, so with Particles on the ash can still be missing.

**Relation.** `keep-together` and `effect-presets` change the same lists.

### `security-block`: say when a security program is in the way

**As** a player whose antivirus blocks PoeRedux, **I want** to be told so, **so that** I do not download it again or look for the fault in the game.

**Rules**
- **SB-1** If Windows says that a file was blocked as harmful (errors 225 and 226), the message is: "A security program blocked PoeRedux. Look at its list of blocked files."
- **SB-2** If access is denied although the file is not read-only, no program holds it and the folder can be written, the message says that a security program *may* be the cause. The app does not claim what it cannot know.
- **SB-3** If `oo2core.dll` is there but access to it is denied, the start check does not say "Download PoeRedux again".
- **SB-4** The app never tells players to turn protection off, as in TD-4. It points to the README, which says how to compare the checksum before a file is allowed.
- **SB-5** The app never adds an exception itself, and never tries again under another name or in another way.
- **SB-6** The log has the path and the number of the error, without naming a program.
- **SB-7** A block in the middle of a run is a stopped run: the originals stay recoverable.

**Accepted when**
- Each case of SB-1 to SB-3, made in a test with a loader or stream that throws the error, gives its message.
- *Given* a file that the game holds open, *then* the message is about the game and not about a security program.

**Check first.** Which error the app really gets when a security program blocks `oo2core.dll`. In the test, .NET reported "Access is denied" for a managed file; a native one may differ.

**Built** on 2026-12-23. Access was denied with file permissions, on Windows 11; no real security program was tried. What was found:
- For a native file, .NET reports only that the DLL was not found. The number of the Windows error is in its text, and the app looks for that.
- "Try again" shows here too, for a player who allowed the file while the app was open.
- If a security program removed `oo2core.dll`, Windows says that it is missing, as for a broken download. The app cannot tell these apart, and still says to download it again.

**Relation.** `right-advice` and `apply-preflight` share their texts with this. `trusted-download` has the checksum that SB-4 needs, so build it first.

### `tell-patches`: say which patches are in the game

**As** a player who comes back after months, or who lost the settings, **I want** to see which patches are in the game, **so that** I can apply the same ones again.

**Rules**
- **TP-1** A button, "What is in the game?", starts the check. It does not run at the start, and it only reads.
- **TP-2** With a backup, a patch counts as found if running it on the originals gives bytes that are in the game. This also tells its options, where the default or the saved ones fit.
- **TP-3** Without a backup, only clear signs count, such as emptied effect packs or renamed keys in the area settings. The result then says "probably".
- **TP-4** What does not fit any patch is counted and shown as "not recognised". Nothing is guessed.
- **TP-5** The switches change only when the player clicks "Use these choices".
- **TP-6** The result can go into a `problem-report`.

**Accepted when**
- *Given* a generated install patched with Camera 3.0 and Effects, and settings that were reset, *when* checked with its backup, *then* both are named, and Camera is shown with options that are not recognised, or with 3.0 if that was saved.
- *Given* the same without the backup, *then* no patch is named that was not applied.
- *Given* a clean game, *then* it says that PoeRedux changed nothing.

**Relation.** `applied-state` remembers this from the next Apply on, and is the better answer for everyone who applies again. Build this only if players still ask after it.

### `recover-originals`: use the originals that are still in the game

**As** a player without a backup, **I want** the originals back without downloading, **so that** I can leave or start again quickly.

**Why it could work.** PoeRedux never changes the game's own bundles. It writes new copies and points the index to them, so the old bytes stay until an update rewrites the bundle. The index no longer says which file they were.

**Rules**
- **OG-1** It is offered only when the originals are lost: after Delete backup, or for a game that is patched without a backup here. It never replaces a backup that works.
- **OG-2** It looks only in ranges of the game's own bundles that no file refers to.
- **OG-3** An original counts as found only if the patches turn it into exactly the bytes in the game, no different original does the same, and there are at least as many copies as files.
- **OG-4** The place in the bundle is a hint and never enough. Emptied effect packs are all the same, so they are not recovered by content.
- **OG-5** All other files stay patched and stay listed as lost. Apply goes on refusing them.
- **OG-6** Before anything is written, the app says how many files it can put back and how many need the launcher. The default answer is to cancel.
- **OG-7** It writes in the same order as Restore, with a crash test for each step.

**Accepted when**
- *Given* a generated install without its backup, *when* recovered, *then* every file that was written equals its original, and the others are unchanged.
- *Given* two files with different originals and the same patched bytes, *then* neither is written.
- *Given* a game update that rewrote a bundle, *then* nothing is taken from old ranges for files that the update replaced.

**Check first, before any code.** Compare the 13,404 matches with the hashes in that install's backup list. One wrong match is enough not to build this.

**Recommendation: do not build it yet.** A third of the files, among them all 3,856 emptied effect packs, would still need the launcher, and verifying there brings back the others too. It is worth building only if nearly all files can be recovered with certainty, or if verifying turns out to be a real burden for players.
