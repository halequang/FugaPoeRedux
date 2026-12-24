# Changelog

One section per version, newest first. The release takes the text of its version from here, and stops when there is none. Before a release, rename "Unreleased" to the version.

## Unreleased

- **New look**: PoeRedux now has the colors and the mark of FunGaming VN. "About PoeRedux…" in the menu names the original by Gineticus and shows its license. The program, your settings and your backups keep their names and places.
- **Updates**: PoeRedux can install a new version by itself. It shows what is new and asks first, and one version can be hidden. New versions now come from runninghorseq/FugaPoeRedux. **Check for a new version** in the menu "…" looks for one without a restart.
- **Find the game**: Without a game file, PoeRedux looks for the installs of Steam, Epic and the standalone client.
- **Setup**: At the first start PoeRedux asks for the game and then for its file, and shows the installs it found. "Look around first" skips it, and **Change** at the top chooses another file later.
- **Several installs**: Each install has its own backup.
- **Game updates**: When the app opens, it says if the game replaced patched files.
- **Wrong game**: Apply is off when the chosen file is from the other game, and one click switches to the right one.
- **Delete backup**: Files that are still patched are never taken for originals. Apply stops until the game files are verified.
- **Damaged backup**: Originals are checked before they are used. Restore puts back the good ones and says which files are still patched.
- **Damaged game files**: After a power cut during an Apply, Restore could take most files for updated ones and delete the backup. It now puts the originals back, keeps the backup and says to verify the game files.
- **Patched elsewhere**: After a new Windows, or in a second Windows account, the app notices that the game is still patched. Apply is off until the game is restored or its files are verified.
- **Missing runtime**: The app says when Windows lacks the Visual C++ runtime, and links to Microsoft's page.
- **Clearer results**: The app names patches with nothing chosen, and unique items that the game does not have.
- **Unique Items**: Four uniques made every Apply fail when they were selected. Hide of the Vendigo in PoE 1 now works. Gatecrasher, Silver Wolves Heirloom and Zalatl's Ire in PoE 2 are left out, because the game has no model for them.
- **All on**: It no longer turns on Black Screen.
- **Small screens**: The window fits on small laptops, and its size is remembered.
- **Checksum**: Each release lists the SHA-256 of its exe, and the README says how to check it and what Windows may show.
- **Kept folders**: A folder added in Effects is also kept in Particles, and the other way round, unless you clear the box. A folder that only one of them keeps says so.
- **Clean, Safe, Custom**: Effects and Particles offer a ready choice above the list of folders. Safe also shows attacks and modifiers of monsters. Nothing changes until you choose it. Custom brings your own list back.
- **Hide only**: Effects and Particles can also hide just the folders you choose, such as those of one skill, and leave everything else.
- **Colors you can tell apart**: "Colors" in Color Mods has a second set of colors that also differ with color blindness. Custom brings your own colors back, and the panel names two colors that are too close.
- **Find a folder**: Type a word such as "ritual" in Effects, Particles or Microtransactions to see the folders of your game, with how many files each keeps, and keep one with a click.
- **Folders by what they show**: The kept folders of Effects, Particles and Microtransactions are in groups such as Bosses, Ground and Leagues, many with a plain name above the path. Search finds the names too.
- **Only what your game has**: Built-in folders that your game does not have move to the end of the list, under "Not in this game". This happens after an Apply or a search, or with a click on Check.
- **Copy to the other game**: The menu beside Minimize copies which patches are on, and the options of Camera, Minimap, Environment, Light and Screen Filters, to the other game. One click brings the old choices back.
- **Switch between installs**: The arrow beside the game file lists the installs you used, those that are patched and those found on this PC. One click chooses another.
- **One icon for all uniques**: "Icon for all" in Unique Items sets the icon of every unique without one of its own. "Use for all" makes them all the same, and can be undone.
- **Paste a list of uniques**: "Paste list" in Unique Items turns on every unique named in the clipboard, and says which names it did not find. Undo takes it back. "Copy list" copies yours for others.
- **When the backup was last good**: "Check the backup" in the menu "…" shows the day of the last check that found every original good. The date goes away when an Apply adds originals, or when a check finds a problem or is stopped.
- **Which install is patched**: when you choose the game file, an install that is patched already says "Patched with PoeRedux".
- **Moved by an update**: Apply says when a folder you kept, or a mod line you colored, is no longer in the game. The panel shows them first, with a button to remove them.
- **One window**: Starting PoeRedux again brings the open window to the front, so two copies no longer overwrite each other's choices.
- **Quieter status bar**: Beside Restore original there is only the button that helps now, such as "Switch to PoE 2" or "Problem in the game?". Check the backup, Delete the backup and Copy report are in the menu "…", and say why when they are off.
- **Basic and Advanced**: Basic shows what most players need on four cards: zoom, map, mod colors and a clearer screen. Advanced has every patch, as before. Both show the same choices, and Basic names what else is on. If you used PoeRedux before, it opens in Advanced.
- **Presets**: Balanced and Info Only above the patches turn on a ready set with one click, and leave zoom, colors and other options alone. Custom brings your own patches back, also after a restart, and Undo takes the click back.
- **Presets at a glance**: Balanced and Info Only say what they show and what they hide. Custom counts your patches, and says when one of them may hide dangers.
- **See the zoom**: A small sketch in Basic and in Camera shows that a higher zoom shows more ground.
- **Undo reset**: After Reset, the button takes it back until you change something else. Reset is off when nothing differs from the defaults.
- **Saved at once**: Choices are saved shortly after each change, not only on Apply or close, so a crash does not lose them. A failed save says so once.
- **Errors**: The app says what helps: close the game, free some space, allow changes to the folder, or verify the game files. Before, it always said to close the game.
- **Delirium fog**: Only the Delirium switch removes it now. Effects used to strip most of it too, so if you use Effects without Delirium, you will see the fog again after the next Apply. Turn on Delirium to remove it.
- **Security programs**: If an antivirus blocks PoeRedux or a game file, the app says where to look, and no longer says to download it again.
- **Checks before Apply**: Before anything changes, the app says if the game is still open, the folder cannot be written, a game file is missing or a drive is too full, and how much room is needed.
- **Read-only files**: If a game file is read-only, the app names it before anything changes, and one click clears that and runs again.
- **One failed patch**: If a patch does not work with your game version, the others are still applied. The app names the one that failed and why, and takes its earlier changes out of the game.
- **Parts that find nothing**: If only a part of a patch finds nothing, such as Fog in Environment, the result and the panel name it.
- **All shown lines**: In Color Mods and Unique Items, one click turns everything the search shows on or off. Color Mods can also move it to a group. Undo takes the last such click back.
- **Damaged settings**: If your settings cannot be read, the app says so and keeps the old file. A single value that is not valid goes back to its default, and a log names it.
- **Files in use**: If another program holds the backup list, a new backup or the settings for a moment, PoeRedux tries again for a short time instead of stopping.
- **Try**: Shows what Apply would change, per patch and in all, and how much room the backup needs, without changing anything.
- **Plain notes**: Each patch says what you will see and what you may miss. The game files it changes are under "Details".
- **Gray buttons**: Apply, Restore original and Delete backup say why they are off, also to screen readers. Without a game file, the status bar asks for one instead of calling the game files untouched.
- **Find the bad patch**: If the game crashes or looks wrong after an Apply, "Problem in the game?" finds the patch that causes it in a few rounds: PoeRedux applies fewer and fewer patches, and you say whether the problem is still there. Your choices are kept.
- **Read the game's error**: "Problem in the game?" first asks for the text of the game's error. PoeRedux says if it changed the file that the error names, and with which patch. This needs one Apply with this version.
- **Questions**: The README answers common questions, such as what to do before and after a game update. The menu … at the top right opens them.
- **Cancel**: An Apply or Restore can be stopped. The game stays as it was before. Closing the window during a run asks whether to stop it.
- **Delete backup**: It says how much space it frees.
- **Screen readers and keyboard**: Every control has a name, the result of an Apply or Restore is announced, and F6 moves between the patches, the panel and the status bar.
- **What is in the game**: A patch whose switch or options changed since the last Apply says "not applied yet", and the Apply button stands out only when something waits.
- **Damaged backup list**: Restore works again: PoeRedux uses the list from before the last save, or makes one from the saved originals and asks before it restores. The damaged list is kept for a bug report.
- **Whole result**: When a result is too long for the status bar, the bar says how many things to look at, and Details lists them all. The last result of each game stays until its next run.
- **Report a problem**: After an error, and in Details, "Copy report" shows a text for a bug report: versions, patches, options and the newest log, without your Windows user name. You read it first, and nothing is sent.
- **Check the backup**: The app says when part of the backup is missing, and "Check the backup" in the menu "…" compares every original with what was saved. A backup on a drive that was away works again once the drive is back.
- **Logs**: The first line names the version of PoeRedux that ran, and the Windows version. It always said 1.0.0.0 before.
- **Crashes**: If PoeRedux closes because of an error, it saves the error in the Logs folder and says so at the next start. Logs of Apply and Restore now show each step and how many files each patch wanted to change.
- **Patches undone on purpose**: If you verified the game files to get rid of the patches, click `Leave it` in the notice and the app stops asking. `Apply again` is beside it.
- **Launcher undoes the patches**: The notice about replaced files now tells a game update from a launcher that puts its own files back. If that happens again after the next Apply, it says that applying again will not help.
- **Icons after an update**: If the game updates while PoeRedux is open, the icon picker shows the new icons without a restart. An icon you chose that is gone stays chosen and says so.
- **Remove PoeRedux**: The new menu beside Minimize restores every patched game and then deletes PoeRedux's own files. The README says how to do it by hand.
- **Vietnamese**: PoeRedux speaks English and Vietnamese. EN and VI at the top change every text at once. Names from the game, the log and the bug report stay as they are.
- **Bosses that return**: With Corpses or Black Screen on, a boss that came back to life could stay invisible, such as Kulemak in PoE 2 (#74). Apply again to get the fix.
- **Power cuts**: If the PC goes off during an Apply or Restore, the game keeps its old files or gets all the new ones. With `Content.ggpk`, PoeRedux may ask you to click **Repair the game** first.
- **Outdated patches**: When a patch finds nothing in the game, PoeRedux says if a newer version is out, with a link, or that there is none yet.
- **Logs**: "Logs" in the menu "…" lists what ran and how it ended, shows each log, and makes a report from the one you choose. After a crash of the app, "Show the log" opens it.

## 1.2.4

- **Unique Items** — Show selected unique drops on the minimap in both games. Search by name, filter by selection and choose an icon for each item. The name and icon stay on the map until pickup. Only identifiable variants appear in the list.
- **Monster Icons** — With `Unknown` enabled, distant monsters can now appear on the minimap while asleep. The patch also restores missing markers when monsters wake up.
- **Color Mods** — The mod list now loads from your installed game when you open the panel. New supported modifiers appear after game updates without waiting for a PoeRedux release.
- **Delirium** — In PoE 2, the patch now removes the second fog layer and the initial burst of fog while keeping the directional wind ribbons. Effects and Particles can still hide the ribbons.
- **Effects and Particles** — Updated the default kept folders in PoE 2 to preserve more boss mechanics, attack warnings and interactive objects. You can edit the exclusions in each patch.
- **Patch storage** — Apply and Restore now compact affected bundles to limit disk usage. Previous bundles stay in place until the new index is saved.
- **Memory usage** — PoeRedux now releases temporary game data after loading minimap icons, unique items and mod descriptions.
