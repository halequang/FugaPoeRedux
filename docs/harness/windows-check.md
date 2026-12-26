# Windows check

One session on Windows with the release exe, on a **copy** of a game. It checks PoeRedux itself: the window, the taskbar, and whether Apply, Cancel and Restore do what they say. The game is not started. Whether the patches work in the game is the question of [play-check.md](play-check.md), which comes after this.

You can stop after any part, but always do "At the end". If something fails, write it down and go on, unless the step says to stop.

## Before you start

1. Get the exe: `./init.sh --publish` makes `artifacts/publish/out/PoeRedux.exe`. Write down its commit.
2. Close the game and PoeRedux. Copy the folder `%LOCALAPPDATA%\PoeRedux` to another place. It holds your choices and your backups.
3. **Restore the real game before you copy it.** Start the exe with the real game file. If it is patched, click **Restore original**. The status bar must say "Game files untouched". If it reports damaged or missing files, stop here and verify the game files in the launcher. A copy of a game that is still patched can take over the backup of the real one.
4. Close PoeRedux. Copy the whole folder of the game to a drive with enough room, such as `D:\PoE test`. Check that the copy is complete before you go on.
5. Start the exe, click **Change** and choose the game file in the copy: `Bundles2\_.index.bin`, or `Content.ggpk`. **From here to the end, the path at the top must be the one of the copy.** Look at it before each Apply.

## Part 1: the window

| For | Do | You must see |
|---|---|---|
| `wrong-game` | Look at the status bar after choosing the copy | "Game files untouched". With a patch on, **Apply** is on |
| `gold-style` | Click **EN** and **VI** at the top, and open a few patches in each | Nothing is cut or overlaps. In Vietnamese, all accents show, as in "Áp dụng" |
| `why-off` | Switch all patches off and hold the pointer on **Apply** | A text says why it is off |
| `undo-reset` | In Camera, change the zoom, click **Reset**, then **Undo reset** | The zoom you had chosen is back |
| `find-game` | Click the arrow beside **Change** | The installs on this PC, with the right launchers |

## Part 2: Apply and the taskbar

Click **Advanced** at the top, choose the preset **Balanced**, and switch on Effects and Particles too, so that the run takes a while.

| For | Do | You must see |
|---|---|---|
| `try-first` | Click **Try** and write down the numbers | "Apply would change …", and how much room the backup needs |
| `see-progress` | Click **Apply** and minimize the window at once. If it asks first because the backup is large, answer, then minimize | The button on the taskbar fills. At the end it flashes, without a sound |
| `see-progress` | Open the window | The flashing stops. The result has the same number of files as Try |
| `apply-restore` | Click **Apply** again | 0 files changed |
| `apply-restore` | Switch one patch off and click **Apply** | The result names files that were restored |
| `backup-check` | In the menu **…**, click **Check the backup**, then **Stop**. Click it again and let it end | Stop answers at once. The second time, all originals are good. Write down how long it took |

## Part 3: stopping

Click **Restore original** first, so that each Apply has work to do. Keep the patches of part 2 on.

| For | Do | You must see |
|---|---|---|
| `cancel-apply` | Click **Apply**, then **Cancel** while it says "Checking" | Within 2 seconds: "Stopped. No game file was changed." |
| `cancel-apply` | Click **Apply** and close the window during the run. Answer **Stop and close** | It asks, stops and closes. At the next start the game is untouched |
| `one-window` | Click **Apply** and start the exe a second time | The open window comes to the front, no second one opens, and the run goes on |

## Part 4: errors

Click **Restore original** first.

| For | Do | You must see |
|---|---|---|
| `read-only-file-guard` | In the properties of the game file in the copy, set "Read-only". Click **Apply** | The file is named, and there is a button **Clear read-only and retry**. It works |
| `see-progress` | Only for a copy with `Bundles2`. Click **Restore original** and switch on only Camera. Run the first command below, click **Apply** and minimize the window at once | The button on the taskbar flashes and is red until you open the window. The status bar says that another program uses a file |
| `see-progress` | Run the second command, then click **Apply** | It works again |

The first command opens the bundles of the copy so that nothing else can read them. It changes nothing. Use the path of your copy, and keep the PowerShell window open:

```powershell
$held = Get-ChildItem 'D:\PoE test\Bundles2' -Recurse -Filter *.bundle.bin | ForEach-Object { [IO.File]::Open($_.FullName, 'Open', 'Read', 'None') }
```

The second one lets go of them. Closing the PowerShell window does the same:

```powershell
$held | ForEach-Object { $_.Close() }
```

With a `Content.ggpk` the error comes before you can minimize the window: write "not looked at".

## At the end

1. Look once more that the path is the one of the copy, and click **Restore original**. The status bar must say that the files were restored, and none is damaged or still patched.
2. Click **Change** and choose the real game file again. It must say "Game files untouched".
3. Close PoeRedux and delete the copy of the game. Do not delete it while it is patched: its backup would stay behind.
4. To get your choices back, copy only `settings.json` from the folder you kept. Never copy the backups back.

## The result

Send this, with **seen**, **failed** or **not looked at** on each line, and what you saw for a failure:

```
Commit of the exe:
Windows version, scaling of the screen:
Game, Steam, Epic or standalone, index or Content.ggpk:
Date:
1 wrong-game, gold-style, why-off, undo-reset, find-game:
2 try-first:
2 see-progress (fills, flashes, stops):
2 apply-restore (0 files, one patch off):
2 backup-check, and how long:
3 cancel-apply (Cancel, close):
3 one-window:
4 read-only-file-guard:
4 see-progress (red):
Restore at the end:
```

Whoever enters it: put date, Windows version, commit, kind of install and what was seen into `evidence` in the file of the feature in `docs/features`, and take out of `open` what is done. A feature is `passing` only when everything its `verify` names was seen.
