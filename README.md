# PoeRedux

![Window](Images/window.png)

PoeRedux edits the files of Path of Exile and Path of Exile 2 to change what the game shows: map mod colors, camera zoom, the minimap and minimap icons, and weather, light, effects and other visual noise. It keeps the original of every file it changes, and **Restore original** puts them back.

## Patches

Click a patch to see its settings in the panel on the right; the switch turns it on or off. **EN** and **VI** at the top change the language of the app: English or Vietnamese.

| Patch | What it does |
|---|---|
| Camera | Sets the starting zoom, from 1.2 to 10, and removes the game's own camera moves. Presets from 1.2 to 2.4 are one click away. |
| Minimap | Shows the whole minimap from the start. The exploration boundary and the faint tint of unexplored areas share color and opacity settings. Floor and edges have separate controls. |
| Color Mods | Gives chosen map and waystone mod lines a group color: Dangerous, Annoying, Good, Great or Neutral. Group colors can be changed, one click sets five that are easy to tell apart, also with color blindness, and each line can move to another group or stay uncolored. The list is read from the game's own mod data, so it holds every line a map or waystone can roll, plus strongbox, Expedition and altar lines in PoE 1. |
| Monster Icons | Adds minimap icons to monsters by rarity, to bosses and to chosen objects: Breach chests, and in PoE 1 also Delve chests, Azmeri wisps and Bestiary beasts. Each switch can use any icon from the game's own icon sheet. |
| Unique Items | Shows the name and a configurable minimap icon for each selected unique drop until pickup. Search by name or filter by selection. **Paste list** turns on the names in the clipboard, one on each line or between commas, and **Copy list** copies yours. Only identifiable variants are listed. Selected items that a game update removed are marked and left out. |
| Atlas Fog | Removes the fog that hides the Atlas. PoE 2 only. |
| Monster Life Bars | Shows a life bar over every monster. |
| Environment | Turns off fog, screen fog, rain, clouds and other weather layers, each with its own switch. |
| Light | Turns off sun and moon light, the light around your character, reflections and bounced light. |
| Shadows | Turns off shadows. |
| Screen Filters | Turns off dark screen edges, background blur and gray-out. |
| Delirium | Removes the fog and ash, including the second fog layer in PoE 2. Effects does not remove the fog. |
| Corpses | Makes bodies vanish a second after monsters die. |
| Particles, Effects, Microtransactions | Remove particle, skill, buff and shop effects. Boss mechanics, dangerous ground, portals, map devices and waypoints are kept, and the list of kept folders can be changed: type a word such as "ritual" to find a folder. A folder you add is kept in both Particles and Effects, unless you clear the box. Particles and Effects also offer Safe, which leaves attacks and modifiers of monsters visible. |
| Loading Screen | Hides the loading screen picture, tip and area name. |
| Black Screen | Makes the game screen black. Experimental. |

## Installation

1. Go to the [Releases page](https://github.com/runninghorseq/FugaPoeRedux/releases). Take this version from nowhere else; a copy from another place can be changed.
2. Download the latest `PoeRedux-vX.Y.Z-win-x64.exe`.
3. Check the file. Each release lists the SHA-256 of its exe under **SHA-256**. In PowerShell, in the folder of the download, run this with your file's name:

   ```powershell
   (Get-FileHash .\PoeRedux-vX.Y.Z-win-x64.exe -Algorithm SHA256).Hash
   ```

   It must print the same 64 characters as the release. If it does not, delete the file and do not open it.
4. Run it. It needs no installation and no separate .NET runtime.

PoeRedux is not signed, so Windows does not know who made it:

- SmartScreen may show **Windows protected your PC**. If the checksum matched, click **More info**, then **Run anyway**. If it did not, click **Don't run**.
- An antivirus may stop a new version for a while, because few people have run it yet. Do not turn off your antivirus or Windows protection for PoeRedux. If the checksum matched, report the file to your antivirus as a false detection, or wait for a later version.

When there is a new version, an **Update** button shows at the top. PoeRedux looks for one when it opens, and when you choose **Check for a new version** in the menu **…**. PoeRedux shows what is new and asks first, and **Hide this version** hides the button until the next one. It then downloads the new version from the same page, checks it, and starts again. Your choices and backups stay. If its folder cannot be changed, PoeRedux opens the page instead.

## Using it

1. Choose your game, then its file. PoeRedux looks for the game in Steam, Epic and the standalone client: click **Continue to the patches** if it found the right one, or choose one if there are several. If it finds none, use **Browse**: the file is `Content.ggpk` in the standalone client's folder, or `Bundles2\_.index.bin` in a Steam or Epic install. If the file is from the other game, PoeRedux says so and offers to switch. Later, **PoE 1** and **PoE 2** at the top switch the game, and **Change** beside the path chooses another file.
2. Turn on the patches you want. **Basic** has the most used ones on four cards, and **Advanced** has all of them with every option; both show the same choices. **Balanced** and **Info Only** turn on a ready set; **Custom** brings your own choice back. In Advanced, **All on** above a column turns on, or off, the whole column. It never turns on Black Screen, which is experimental.
3. Close the game and click **Apply**. While it works, **Cancel** stands in its place: it stops and leaves the game as it was before.

Apply always starts from the original files: a patch you turn off gets its files back on the next Apply, and changing a setting does not stack on the earlier result. A game update replaces patched files, so apply again after each update. When PoeRedux opens and finds that patched files were replaced, the status bar says so.

To apply again with one click, choose **Create a shortcut** in the menu **…** once. The shortcut on your desktop applies your saved choices to that game and shows the result in a small window. If something needs your decision, it changes nothing and offers to open PoeRedux. `PoeRedux.exe --apply poe1` or `poe2` does the same.

The status bar at the bottom shows the progress of an Apply or Restore, then its result; otherwise it shows how many game files are patched. Its dot is green after a success, yellow after a warning and red after an error.

**Profiles…** in the menu **…** saves your choices under a name and switches between them. The game changes when you click Apply. You can export a profile as a file for a friend, and import one: PoeRedux shows what is in it first.

Settings are saved in `%LOCALAPPDATA%\PoeRedux\settings.json`. Every Apply and Restore writes a log to `%LOCALAPPDATA%\PoeRedux\Logs`; attach it to a bug report. **Logs** in the menu **…** shows them, with how each run ended, and leaves out your Windows user name and the place of the game.

## Backups

Before a patch changes a game file for the first time, PoeRedux copies the original into a backup:

```
%LOCALAPPDATA%\PoeRedux\Backups\
    poe1.zip, poe1.2.zip, ...    originals (Path of Exile 1)
    poe1.backup.json             which files PoeRedux changed and what it wrote
    poe2.zip, poe2.2.zip, ...    originals (Path of Exile 2)
    poe2.backup.json
    poe1-2\, poe2-2\, ...        the same for a second install of a game
```

Each install, such as Steam and the standalone client, has its own backup, so restoring one leaves the other as it is. A backup is found again after the game folder is moved.

The backup is in your Windows account, and the game is not. Click **Restore original** before you install Windows again. If the game is patched and its backup is in another Windows account or gone, PoeRedux says so and does not patch it until it is restored there or its files are verified.

**Restore original** writes the originals back and deletes the backup. Each original is checked first: if one is damaged, its file stays patched, and PoeRedux asks you to verify the game files. If a game update replaced a file after PoeRedux changed it, that file is left as the update made it: its stored original belongs to the old game version.

**Delete the backup…** in the menu **…** deletes the backup after asking, and says how much room that frees. Do not delete it while patches are applied: without it, Restore original cannot undo them, and Apply stops until the game files are verified, so that patches do not stack. On Steam, *Properties > Installed Files > Verify integrity of game files* replaces changed files with Steam's copies. In the standalone client, `PackCheck.exe` does the same.

## Questions

**Do I have to click Restore original before a game update?** No. The update replaces the files it changes, and PoeRedux patches the new ones when you apply again.

**What do I do after an update?** Open PoeRedux: the status bar says if the update replaced patched files. Close the game and apply again. The [shortcut](#using-it) does that with one click.

**Will it work in a new league?** Nobody can know before the update is out. Apply again after it: patches that still fit are applied, and PoeRedux names those that fail or find nothing.

**PoeRedux says "Nothing found" for a patch. What now?** The other patches are applied, and this one changes nothing. Usually a game update moved its files: get the newest version from the [Releases page](https://github.com/runninghorseq/FugaPoeRedux/releases), or open an issue if you have it.

**The game does not start, crashes or looks wrong. What now?** Close it, verify its files in your launcher (see [Backups](#backups) for how) and apply again. If the problem is still there, click **Problem in the game?** at the bottom of the window, which is there while the game is patched. There PoeRedux says which patch changed the file that the game's error names, or finds the patch that causes the problem by trying, or shows that no patch does.

**The ground is hidden by fog after I zoomed the camera out. What now?** Fog gets thicker with distance, so a high zoom in **Camera** can hide the whole area, such as The Twilight Strand in PoE 1. Close the game, switch on **Environment** with its **Fog** switch, and apply again. If the ground is still missing or cut off, choose a lower zoom.

**Can I be banned for using it?** PoeRedux changes files of the game, and whether that is allowed is decided by the game's terms. Nobody here can promise you anything about it.

## Removing PoeRedux

Deleting `PoeRedux.exe` alone leaves the game patched and the backups on the disk. Do this instead:

1. Close the game, open the menu **…** at the top right and choose **Remove PoeRedux's files…**. PoeRedux restores every install it has a backup of, one after the other. Then it asks before it deletes `%LOCALAPPDATA%\PoeRedux` with your choices, settings and logs, and closes.
2. Delete `PoeRedux.exe`.

If an install cannot be restored, PoeRedux says why and deletes nothing more: its backup may still be needed.

To do it by hand, click **Restore original** for each game and each install first. Only then delete `%LOCALAPPDATA%\PoeRedux` and the exe.

## System requirements

- Windows 10 version 2004 or later, or Windows 11.
- The Microsoft Visual C++ runtime (X64). Most PCs have it. If it is missing, PoeRedux says so and opens [Microsoft's page](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist).

## Support

For bugs and suggestions, open an issue in the [GitHub repository](https://github.com/runninghorseq/FugaPoeRedux/issues).

## Building and testing

You need Git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). On Windows, run the scripts in Git Bash.

```bash
git clone https://github.com/runninghorseq/FugaPoeRedux.git
cd FugaPoeRedux
./init.sh             # Debug build, tests and consistency checks
./init.sh --render    # also draws the window to artifacts/render, and opens it briefly
./init.sh --publish   # also builds artifacts/publish/out/PoeRedux.exe
./init.sh --all       # everything above
```

To run only a part:

```bash
dotnet build PoeRedux.slnx
dotnet test --project PoeRedux.Tests
dotnet test --project PoeRedux.Tests --filter-method "*Restore*"   # only tests with this in their name
```

None of this opens your game files. The code can be built and tested on macOS and Linux too, but the app itself is for Windows.

To try a Debug build without touching your own settings and backups, give it a folder of its own:

```bash
PoeRedux.Shell/bin/Debug/net10.0/PoeRedux.exe --data "D:/poeredux-test"
```

Apply and Restore still change the game file that you choose there, so choose a copy of the game.

To check every patch against a real game, give the check its `Content.ggpk` or `Bundles2/_.index.bin`. It only reads:

```bash
dotnet run scripts/game-check.cs -- "<game folder>/Bundles2/_.index.bin"
```

| Folder | Contents |
|---|---|
| `PoeRedux.Core` | The patches, the readers for the game's formats, and Apply, Restore and backups. |
| `PoeRedux.Shell` | The window, made with Avalonia. |
| `PoeRedux.Tests` | The tests. They run on a small generated game, not a real one. |

Before you change the code, read [AGENTS.md](AGENTS.md): it has the safety rules and the steps for adding a patch. Changes in each version are in [CHANGELOG.md](CHANGELOG.md), and those of the next one in [docs/changes](docs/changes/README.md).

## License

PoeRedux is under the [MIT License](LICENSE).
