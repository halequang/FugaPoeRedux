# When the game crashes: features from the log window

Three features for the [design](../design/ui-ux-design.md) of 2026-12-23. The owner chose this plan on that day over a second one, which collected more logs. "In the design" below means the first draft of its log window. `named-file` and `recent-logs` are built. The other features of that design are in [requirements.md](requirements.md), and the rules "For every feature here" hold. "Read" means that it was read in the code of `main` at 007218a, not run.

## What players need

A player whose game stops wants to know two things: is it PoeRedux, and what do I do now? Four reports on upstream were read for this. Three have pictures of the game's own error window (#28, #59, #68), and **all four pictures name the file:**

| Issue | What the game says |
|---|---|
| #28 | `"Metadata/Effects/Environment/League_Affliction/fogAttachment.ao": Error: Wrong version number` |
| #59 | `File not found: Metadata/StatDescriptions/minion_skill_stat_descriptions.txt` |
| #59 | `"Metadata/StatDescriptions/stat_descriptions.csd": Stat does not exist in Stats table: brequel_currency_fruit_mutated_currency_chance_+%` |
| #68 | `"Data/StatDescriptions/stat_descriptions.csd": Stat does not exist in Stats table: local_maximum_sockets_+` |

The player had the answer on the screen, and had to open an issue to have it read. So the first feature reads that text. Collecting more logs comes last.

## What is there already, and what is not

| In the design | State |
|---|---|
| Logs of every run, with stages and crashes of the app | Built: `true-log` |
| Report with versions, patches, options and newest log, without names | Built: `problem-report`, as "Copy report" |
| Finding the bad patch | Built: `find-bad-patch`, as "Problem in the game?" |
| Reading the game's error | Built: `named-file` |
| List of recent logs | Built: `recent-logs` |
| `Client.txt` in the report | New: `game-log` |
| Windows crash files | Left out, see below |

| | Feature | Size | Can lose data | Needs first |
|---|---|---|---|---|
| **Built** | `named-file` | M | No | Nothing |
| **Built** | `recent-logs` | S | No | Nothing |
| **Later** | `game-log` | M | No, but can show private chat | A real `Client.txt` of each game |

## The features

### `named-file`: what the game's error means

**As** a player whose game stopped with an error, **I want** to give PoeRedux its text, **so that** I know if a patch is the cause and what to do.

**Today** (read) the backup list knows whether a file is patched, but not by which patch. The plan of an Apply does know, and forgets it afterwards.

**Rules**
- **NF-1** "Problem in the game?" first asks: "Did the game show an error? Type or paste its text here." Without one, `find-bad-patch` starts as today.
- **NF-2** The app finds the file name in the text, with or without quotes, in capitals or small letters, with `/` or `\`. The rest of the text does not matter, and it can be in any language.
- **NF-3** Apply saves for each file which patches changed it. This is kept for each install, beside the backup list and not in it, so that older versions still read their list.
- **NF-4** The answer is one of these:

| What the app finds | English | Vietnamese |
|---|---|---|
| Patched by one patch | Delirium changed this file. Verify the game files, then apply again. If the error comes back, leave Delirium off. | Mục Delirium đã sửa tệp này. Hãy kiểm tra lại tệp game rồi áp dụng lại. Nếu vẫn lỗi, hãy tắt Delirium. |
| Patched by several | Effects and Particles changed this file. Verify the game files, then apply again. If the error comes back, search for the patch. | Các mục Effects, Particles đã sửa tệp này. Hãy kiểm tra lại tệp game rồi áp dụng lại. Nếu vẫn lỗi, hãy tìm mục gây lỗi. |
| Patched, but not known by which | PoeRedux changed this file. Verify the game files, then apply again. | PoeRedux đã sửa tệp này. Hãy kiểm tra lại tệp game rồi áp dụng lại. |
| Not patched | PoeRedux did not change this file. Another patched file can still be the cause: search for the patch. | PoeRedux không sửa tệp này. Một tệp khác đã vá vẫn có thể là nguyên nhân: hãy tìm mục gây lỗi. |
| No file name in the text | No file name found. Copy the whole text of the error, or search for the patch. | Không thấy tên tệp. Hãy chép toàn bộ nội dung lỗi, hoặc tìm mục gây lỗi. |

- **NF-5** The app never says that a patch is the cause. It says that the patch changed the file.
- **NF-6** "Leave Delirium off" only changes the switch, with Undo. Nothing is applied without a click on Apply.
- **NF-7** The typed text and the answer go into the next "Copy report".
- **NF-8** The game's file is not opened for this. It works while the game runs.

**Accepted when**
- *Given* Delirium applied, *when* the text of #28 is typed, *then* the answer names Delirium.
- *Given* the four texts above, *then* the file name is found in each.
- *Given* an install patched by an older version, *then* the third answer comes, and no patch is guessed.
- *Given* a file that two patches changed, *then* both are named.

**Built** on 2026-12-23, and not yet tried with a real error of the game. Choices made while building it:
- The record of NF-3 is `poeN.patched-by.json` beside the backup list. Each file has the start of the hash that was written. If the list has another hash, as after an Apply of an older version, the record is out of date and the third answer comes.
- An Apply does not fail when this record cannot be saved.
- If the text names several files, a patched one goes first. The panel shows the name of the file it means.
- A name without its folder, such as `fogAttachment.ao`, is not enough: many files share one name.
- The search takes one more click than before: "There was no error" in the panel.

**Measure.** New issues with a picture of the error and nothing else. #28, #59 and #68 began like that, #68 with a list of the patches.

### `recent-logs`: see what ran

**As** a player or helper, **I want** to see the last runs in the app, **so that** I find the right log without knowing the folder.

**Rules**
- **LW-1** "Logs" is in the menu "…" beside "Questions and answers". The status bar gets no new button: it is full.
- **LW-2** Each row has the date, what ran, the game, and Done, Warnings, Failed or Not finished. The word is always there, not only a color.
- **LW-3** The result comes from a line that each run writes at its end. A log without that line, such as one from an older version, shows no result. It is never called failed.
- **LW-4** A click shows the log, with names and folders hidden as in RP-3. "Open the Logs folder" shows the real files, and says that names are not hidden there.
- **LW-5** "Copy report" for a chosen run uses that log in place of the newest.
- **LW-6** After a crash of the app, the notice of TL-5 has a link that opens this window at that log.
- **LW-7** Logs stay in English, and the window follows the chosen language.

**Accepted when**
- *Given* a run that was cut off, *then* it says "Not finished".
- *Given* a user name in a log, *then* it is not in the window and not in the copied text.
- *Given* no logs, *then* the window says so.

**Built** on 2026-12-24. Choices made while building it:
- Each run writes at its start that its last line says how it ended. A log with that promise and without the end is "Not finished". A log without the promise is from an older version and shows no result.
- There is a fifth word, "Stopped", for a run that the player stopped.
- The list has Apply, Restore, Try, Repair, Check, Remove, updates and crashes. Logs that the app writes by itself, such as the search for installs, are only in the folder.
- Beside a chosen log, the report says that everything above it is from now, because the choices may have changed since.
- "Logs" is off while the app works, as the report is.

### `game-log`: what the game wrote

**As** the person who helps, **I want** the game's own last lines, **so that** I can help with a crash that shows no error window.

**The risk.** The design removes chat by its signs `@From`, `@To`, `$` and `#`. That misses party (`%`) and guild (`&`), and probably local chat, which may have no sign at all. Lines about areas and deaths can hold character names. A list of what to remove is never complete, so this feature turns it around: only lines known to be harmless are taken.

**Rules**
- **GL-1** Only lines of kinds on a fixed list are taken, such as errors of the engine and "Generating level". Every other line is left out, and the report says how many.
- **GL-2** What is taken also goes through RP-3.
- **GL-3** It is off until the player ticks "Add the game's log" in the report, and the text is shown before it can be copied (RP-4).
- **GL-4** The app reads at most the last 1 MB, never writes to the file, and takes at most 200 lines.
- **GL-5** The file is looked for in `logs` in the game's folder. If it is not there, the report says so.
- **GL-6** The app says nothing about the cause from these lines.

**Accepted when**
- *Given* a real log of each game with every kind of chat, *then* no chat line, character name or account name is in the report.
- *Given* a kind of line that the app does not know, *then* it is left out.
- *Given* a log of several hundred MB, *then* the window does not wait for it.

**Check first.** The owner or a player looks at one real `Client.txt` per game, on their own PC, and writes down the kinds of lines. Do not build it if the last lines before a crash say nothing useful.

## Left out

- **Windows crash files** (`%LOCALAPPDATA%\CrashDumps`). Windows makes them only after an administrator switched that on, so for most players the folder is empty or missing. A file name and a time do not help anyone, and the file itself can hold anything the game had in memory.
- **Windows' event log.** It may name the game's exe and an address, but not a patch.
- **A .zip to send.** The player cannot easily see what is in it, which breaks RP-4. Text can be read before it is pasted.
- **Sending by itself.** The app sends nothing.

## Decisions for the owner

1. **Where does "Report" lead?** The prototype names `@fungamingvnbot` beside GitHub. Recommended: one place only, because two places mean two lists of problems. **Decided on 2026-12-23:** the issue page of this project, `runninghorseq/FugaPoeRedux`. Issues are still turned off there and must be turned on first, or the page does not open.
2. **Is there a real `Client.txt`** of each game to look at? Without it, `game-log` waits.
