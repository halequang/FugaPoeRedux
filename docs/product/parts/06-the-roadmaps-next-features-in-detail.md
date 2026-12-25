# Part 6: the roadmap's next features in detail

No new features: these four were stories in the [roadmap](../roadmap.md), too open to build or test from. Where a rule rests on something that only a real PC or game can show, it says so.

| Feature | Can be built without the game | Needs the owner for |
|---|---|---|
| `find-game` | Yes, with made-up launcher files | One look at a PC with each launcher |
| `effect-presets` | Yes | The dangers in EP-6, and the frame rate |
| `apply-preflight` | Yes, but for the open game | One try with the game running |
| `corpse-boss-revive` | Built, not seen in a game | The test below |

### `find-game`: fill in the game file

**As** a Steam user, **I want** the app to find my game, **so that** I do not need to know what `_.index.bin` is.

**Rules**
- **FG-1** The search runs when the chosen game has no path, or its file is gone. A path that works is never replaced.
- **FG-2** It reads what the launchers wrote about themselves, and never scans drives:

| Launcher | Where to look | Game file |
|---|---|---|
| Steam | Steam's folder from the registry, then every library in `steamapps/libraryfolders.vdf`, then the game's `appmanifest` file | `Bundles2/_.index.bin` |
| Epic | The launcher's manifest files under `%ProgramData%` | `Bundles2/_.index.bin` |
| Standalone | The install folder in Grinding Gear Games' registry key | `Content.ggpk` |

- **FG-3** A result counts only if the file exists. If it is from the other game, as `wrong-game` tells it, it is offered for that game instead.
- **FG-4** One result is filled in, and the status bar says: "Found your Steam install of PoE 2." Nothing is applied.
- **FG-5** Several are offered as a list with launcher and folder. None is chosen for the player.
- **FG-6** With no result, today's hint stays, and Browse opens in a likely folder if there is one.
- **FG-7** A launcher that is missing, or whose files cannot be read, is skipped without a message. The log names it.
- **FG-8** The search never holds up the window, and gives up after 5 seconds.

**Accepted when**
- *Given* a Steam library on a second drive, *when* the app starts without a path, *then* the file is filled in.
- *Given* Steam and standalone installs of one game, *when* the app starts, *then* both are listed and Apply stays off until one is chosen.
- *Given* a library list that names a drive that is unplugged, *then* the other libraries are still searched.
- *Given* a broken `libraryfolders.vdf`, *then* the app starts as today.

**Built** on 2026-12-22, tested with made-up launcher files only. How sure each place in FG-2 is:

| Place | Source |
|---|---|
| Steam's registry key, `libraryfolders.vdf`, the folder names | Upstream pull request #26 by oubahell (closed, not merged), whose author reports trying it on a PC. No code was taken from it |
| Steam's id for PoE 2, 2694490 | The game's store page |
| Steam's id for PoE 1, 238960 | SteamDB, which does not name the game clearly |
| The standalone key of PoE 2 | A post in the game's forum. PoE 1's is assumed to be alike |
| Epic's manifest folder and format | Other tools. Nobody confirmed the name that Epic gives the games |

Choices made while building it:
- A standalone install may have only `_.index.bin`, so both files are looked for. The Windows uninstall list is a second place to look.
- FG-3: the launcher says which game it is. The file itself is read only after it is filled in, and then the switch of `wrong-game` is offered.
- FG-7: a log is written once per start, and only if something could not be read or nothing was found. Otherwise the logs of Apply would be pushed out.
- FG-8: a launcher that takes too long is left out, and the results of the others count.

**Relation.** The list is the one of `recent-installs`. `starter-set` shows after this.

### `effect-presets`: choose how much to hide

**As** a player, **I want** to hide clutter but see what can kill me, **so that** I do not have to know folder names.

**Today:** the default keeps 132 folders for Effects in PoE 1 and 169 in PoE 2, chosen one by one. A danger that is not among them is hidden.

**Rules**
- **EP-1** Effects and Particles each offer Clean, Safe and Custom above the list of kept folders.
- **EP-2** Clean is today's default. Safe is Clean plus these folders. Custom is any other list.

| Folder | Effects | Particles |
|---|---|---|
| `metadata/effects/spells/monsters_effects` | Yes | Yes |
| `metadata/monsters/monstermods` | Yes | Yes |
| `metadata/particles/monster_effects` | No such files | Yes |

  Safe also turns on "Show dangerous ground" of `ground-dangers`: on a real PoE 2 install, burning, shocking and ice ground were in none of these folders. This waits for the look in the game that `ground-dangers` needs.
- **EP-3** Changing the list by hand makes it Custom. If the list then equals Clean or Safe again, that name shows again.
- **EP-4** The name of the choice is saved, not only the folders. Otherwise a later version that improves Safe would leave players on the old list and call it Custom.
- **EP-5** Settings from an older version load unchanged, and get the name that fits their list. An older version that reads new settings still gets the right folders.
- **EP-6** With Safe, these are visible in both games: elemental circles, chaos projectiles, stormcaller runes and volatiles, as named in #71.
- **EP-7** Going from Custom to Clean or Safe asks first, because the player's own list is lost, unless `undo-reset` is built.
- **EP-8** The panel says that Safe shows more and costs frames per second. It gives a number only if one was measured.
- **EP-9** Clean stays the default for everyone who already uses the patch.

**Accepted when**
- *Given* Clean, *when* Safe is clicked, *then* the row says "Safe" and Apply gives those files their originals back.
- *Given* settings from 1.2.4 with one folder added, *when* they load, *then* the choice is Custom with the same folders.
- *Given* Safe and a new version with a longer list, *when* it opens, *then* the choice is Safe with the new list.

**Found while writing this.** The two folders reported in #71 are not enough. In a run with both of them kept, Particles still emptied a file under `metadata/particles/monster_effects`, where the default itself keeps 19 folders in PoE 1 and 24 in PoE 2.

**Built** on 2026-12-23, with Clean for everyone. Not yet tried in a game. Choices made while building it:
- EP-7: there is no question. Custom brings the last own list back, also after a Reset, until the app is closed.
- Safe is saved by name and with its folders. A version that does not know the name reads the folders.
- With Safe in one patch and Clean in the other, a line says that half is still hidden, with a button for Safe in both. The player's own list in the other patch is never replaced this way.
- EP-6 is known from file names only. In the list of files that Effects changed in one PoE 2 install, 74 with "volatile" and 24 with "stormcall" in the path are in the folders of Safe. Most others are skills of players; three are in `metadata/monsters/leaguedelirium`.
- A folder can be typed with capitals or `\`.

**Open.** Should new users start on Safe? Recommended, if the owner finds it still clearly faster than no patch.

**Relation.** `folder-search` helps with Custom. Until then, a folder typed with capitals or `\` leaves Add off without a reason, as a run showed. Accept both forms as part of this feature: it is one line.

### `apply-preflight`: check before writing

**As** a player, **I want** to know what is in the way before anything changes, **so that** I can fix it and go on.

**Rules**
- **AP-1** Before Apply and Restore, these are checked in this order. The first that fails stops the run:

| Check | How | Message |
|---|---|---|
| No file is read-only | See `read-only-file-guard` | "_.index.bin is read-only. Clear that in its properties, then apply again." |
| The game is closed | The game file can be opened for writing | "Close Path of Exile 2, then apply again." |
| The folder can be written | A small file is made in the bundle folder and deleted | "Windows does not let PoeRedux change this folder. Check that it is not read-only." |
| The bundles are there | Those that the patches read exist | "Verify the game files in your launcher, then apply again." |
| There is room | See AP-3 | "Drive D: needs 1.4 GB more. Free some space, then apply again." |

- **AP-2** The file decides whether the game is open, not a list of program names. A name may only improve the message: if another program holds the file, it says "Another program is using the game files."
- **AP-3** Room is checked once the run knows what it will write, and before it writes: the new files on the game's drive, and the new originals on the backup's drive. If both are on one drive, the two are added up.
- **AP-4** The need is counted before compression, so it is never too low. The message says "up to" when that matters.
- **AP-5** For Restore, the messages end in "then restore again."
- **AP-6** A check that cannot be made, such as free space on a network drive, does not stop the run. The log says so.
- **AP-7** A failed check changes no game file and no backup, and leaves no test file behind.
- **AP-8** The checks before reading take less than half a second.

**Accepted when**
- Each row of AP-1, made on purpose in a test, gives its message, and a comparison of all files shows no change.
- *Given* the running game on Windows, *when* the player applies, *then* the first message shows, for `_.index.bin` and `Content.ggpk`.
- *Given* room for the game's part but not for the backup's on the same drive, *then* the run stops.

**Relation.** The texts are those of `right-advice`, which covers what still fails during the run.

### `read-only-file-guard`: name a read-only game file, and offer to change it

**As** a player whose game file has the Windows Read-only attribute, **I want** PoeRedux to say which file it is and to clear it, **so that** Apply does not fail with "access denied".

**Rules**
- **RO-1** Before Apply and Restore open the game file, the attribute is checked on it and on PoeRedux's own `Folders/PoeRedux_N.bundle.bin`, which a run replaces. The game's bundles are only read, so theirs does not matter.
- **RO-2** If one is read-only, the run stops before it touches the game or the backup, names the file, and offers "Clear read-only and retry". That removes the attribute from the files it named, and nothing else, and then runs the same Apply, Restore or round of a search again.

**Accepted when** *given* a read-only `_.index.bin` or `Content.ggpk`, *when* the player applies, *then* the message names it, no file of the game or the backup has changed, and one click finishes the Apply.

**Relation.** The first check of `apply-preflight`. Remove PoeRedux names the file too, without the button.

### `corpse-boss-revive`: keep revived bosses visible

**As** a player, **I want** to see the boss I am fighting, **so that** I do not die to nothing.

**What is known.** #74 reports that Kulemak is invisible in his second phase. The reporter suspects Corpses and did not test it.

**What the code says.** Corpses stops drawing a monster a second after it dies, and also one that appears already dead. It is drawn again only when its "Revive" action starts. A boss that returns in another way would stay invisible. That fits the report.

**What the game files say,** read on 2026-12-23. Kulemak has no "Revive" action. He returns with "Emerge2" and "Emerge3", whose animations are `revive_01` and `epic_revive_01`, so Corpses never drew him again. The lightning golem boss of Incursion in PoE 1 returns with "Emerge", also without "Revive". Both games have an event for every return, `on_revive`, and PoE 1 draws some of its own monsters again in it. No monster hides itself there.

**Built** on 2026-12-23, before the test, because the files showed the cause: `on_revive` draws the monster, and Corpses does so once more a second later, when the delay of a death just before the return has run out. The test now checks the fix.

**Test for the owner,** in PoE 2 at Kulemak, with a version that has the fix. Apply before each fight, and note whether he is visible in every phase:

| Fight | Patches on | If he is invisible |
|---|---|---|
| 1 | Only Corpses | The fix is not enough: use CB-3 |
| 2 | Only Effects and Particles | They are the cause: his folder is missing from the kept ones, and this moves to `effect-presets` |
| 3 | None | The game itself does it: close this feature |

Fights 2 and 3 are needed only if he is visible in fight 1. A recording of the moment he returns helps to find the action the game uses.

**Rules**
- **CB-1** A monster that can fight is always drawn, however it came back.
- **CB-2** Ordinary bodies still vanish a second after death, and bodies that were there from the start stay hidden.
- **CB-3** If the game file has no sure sign of a monster's return, bosses are left out of the patch as a whole. A visible body is better than an invisible boss.
- **CB-4** Black Screen hides bodies with the same code, and gets the same fix.

**Accepted when** Kulemak is visible in every phase with Corpses on, and at least two other bosses that die and return, one in each game, are too.
