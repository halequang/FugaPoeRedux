# Part 7: what players asked for

Five features from the upstream issues. All 77 issues and pull requests were read again on 2026-12-22, this time for requests that no feature here covers. Most were written for older versions, and most have no votes, so they show that a wish exists and not how many share it.

| Request | What happens today | Issues | Feature |
|---|---|---|---|
| "DLL not found" on a fresh Windows | `oo2core.dll`, which the app brings along, needs `VCRUNTIME140.dll`. Windows does not always have it, and the app did not check. Built | #19, #34, #38 | `start-check` |
| Hide one annoying skill, not all | Effects and Particles hide everything except a list. To hide one skill, all others would have to be on that list | #5, #21, #36, #44, #45 | `hide-only` |
| Most of the ground is missing at a high zoom | Camera offers up to 10 and does not say where the picture breaks. The screenshot is from PoE 2; its zoom is not given | #73 | `zoom-limit` |
| "It's easy to lose track of" the own marker on the minimap | Minimap changes walls and floor, but not the marker | #58 | `player-marker` |
| Must I restore before a game update? Will it work in the new league? | The README does not answer | #30, #49, #72 | `player-questions` |

| | Feature | Size |
|---|---|---|
| **Built** | `start-check` | S |
| **Built** | `hide-only` | M |
| **Next** | `zoom-limit` | S |
| **Next** | `player-questions` | S |
| **Later** | `player-marker` | not known |

### `start-check`: say what Windows is missing

**As** a player with a new PC, **I want** the app to run or to say what it needs, **so that** I do not download DLL files from unknown sites. In #19 and #34 players did just that.

**Rules**
- **RT-1** The release does not bring `VCRUNTIME140.dll` along. Microsoft lets only licensed Visual Studio users distribute it, and the owner decided on 2026-12-22 to keep to the message and the button.
- **RT-2** At the start, before a game file is opened, the app loads `oo2core.dll` once.
- **RT-3** If that fails, the window says: "The Visual C++ runtime that PoeRedux needs is missing." A button opens Microsoft's own download page.
- **RT-4** Apply and Restore are off until it works. "Try again" checks without a restart, if Windows allows that.
- **RT-5** The app never downloads or installs it by itself, and never points to another site.
- **RT-6** The log has the full error.

**Accepted when** *given* a clean Windows without the runtime, *when* the released exe starts, *then* it works, or RT-3 shows.

**Known.** The import was read from the DLL in this repository. The error itself was not reproduced: it needs a clean Windows, such as Windows Sandbox.

**Built** on 2026-12-22, and not yet tried on Windows. Choices made while building it:
- The check loads Oodle the way the bundle library does, and only on Windows: there is no Oodle for other systems.
- If the runtime is there and `oo2core.dll` still cannot be loaded, the app says to download PoeRedux again.
- After a "Try again" that did not help, the text changes to "still missing", so that the button does not seem dead.

### `hide-only`: hide only the chosen effects

**As** a player whose eyes hurt from one skill, **I want** to hide that one, **so that** I still see everything else.

**Rules**
- **HO-1** Effects and Particles each get a second way to choose: "Hide everything except" as today, or "Hide only these".
- **HO-2** Each way has its own list. Switching between them loses neither.
- **HO-3** Folders match as they do today, by the start of their path. Shop effects stay with their own patch.
- **HO-4** An empty "Hide only these" list is `nothing-chosen`: the row says so, and nothing is hidden.
- **HO-5** Settings of older versions load as "Hide everything except", unchanged.
- **HO-6** A ready-made entry, such as Shock Nova or the Wretched Defiler, is offered only after someone saw in the game that it hides the right effect and nothing else. A comment says who, when and in which game.

**Accepted when**
- *Given* one folder in "Hide only these", *when* applied, *then* only files under it change.
- *Given* a change from one way to the other, *when* applied, *then* files that are no longer hidden hold their originals.

**Relation.** Build it after `effect-presets`, whose choices are in the same place: "Hide only these" becomes one more choice there and not a second switch. Without `folder-search` only people who know the folders can use it.

**Limit.** #2 and #8 say that some skills stay visible even with everything hidden. This does not change that.

**Built** 2026-12-23, without the ready-made entries of HO-6: those wait for a look in the game. Choices made while building it:
- It is a fourth choice, "Hide only", beside Clean, Safe and Custom. The kept folders are saved while it is in use, and the hidden ones while it is not. The list that waits does not make a patch "not applied yet".
- The other patch is never switched by itself. While the two are in different ways, "Also in Particles" is gone, because a folder to hide would land among those Particles keeps. A line says what the other patch still does, with a button that hides the same folders there.
- An older version that reads these settings ignores the hidden folders and hides everything except the kept ones.
- When a hidden folder is no longer in the game, Apply says that its effects may show again.

### `zoom-limit`: say where the picture breaks

**As** a player, **I want** to know how far I can zoom out, **so that** I do not walk over ground that is not there.

**Rules**
- **ZL-1** For each game, the highest zoom at which the ground is complete is measured in the game, and the number is in the code with date and place.
- **ZL-2** Above it, the panel says: "At this zoom, parts of the ground may be missing."
- **ZL-3** The player can still choose it. The range up to 10 stays.
- **ZL-4** All one-click presets are at or below it.
- **ZL-5** A zoom that is already saved is never changed.

**Accepted when** the ground is complete at the limit in a town, an open area and a map, at 16:9 and 21:9, in each game.

**Check first.** Whether zoom alone causes it. The screenshot may show other patches too. If the game has a setting for how far it draws, a fix is better than a warning.

### `player-questions`: answers in one place

**As** a player, **I want** the common questions answered, **so that** I do not have to open an issue and wait.

**Rules**
- **PQ-1** The README gets a section "Questions", and the app links to it.
- **PQ-2** It answers at least: Do I restore before a game update? What do I do after one? Will it work in a new league? A patch found nothing, what now? The game does not start, what now?
- **PQ-3** Each answer was checked against what the app does, and is at most three sentences.
- **PQ-4** On the question of bans (#49), it says only what is known: the app changes game files, and whether that is allowed is decided by the game's terms. It gives no promise.

**Accepted when** the questions of #30, #49 and #72 can be answered with a link.

**Relation.** `leave-clean` adds "Removing PoeRedux" to the README. Both fit in one change. For PQ-4 see the roadmap's second decision.

**Built** on 2026-12-23. "Questions and answers" is in the menu that `leave-clean` made. It opens the README of the repository that the releases come from, so the section is there once this version is merged into it. `scripts/check.cs` fails when the heading is gone.

### `player-marker`: find yourself on the minimap

**As** a player in a crowded fight, **I want** a marker I can see, **so that** I know where I am.

**Rules**
- **PM-1** Minimap gets a color and a size for the player's own marker. Other shapes come only if the game's icons allow it.
- **PM-2** The defaults look like the game's own.
- **PM-3** Party members keep their markers, so that nobody mistakes one for the other.

**Accepted when** the marker is easy to find in a screenshot with 20 monster icons, in both games, and party members look as before.

**Check first.** Which file draws the marker. This is not known. If the game draws it from the program itself and not from a file, close this feature.

### Asked for, but not planned

| Request | Why |
|---|---|
| A route for PoE 2 quests (#58) | The upstream author said no. It also needs the player's position, like #62 in the roadmap |
| Shrink `Content.ggpk` (#34) | It rewrites the game's largest file for one request. An error there costs a full download |
