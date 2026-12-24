# UI design: setup, Basic and Advanced, English and Vietnamese

A proposal for a new window, in the Obsidian and Gold style of FunGaming VN. Nothing of it is built. It was compared with the window of `main` at bbb9c83 on 2026-12-23. Try it in the [prototype](ui-ux-prototype.html): open the file in a browser, and choose a state in the bar above the window. The prototype loads its fonts from Google; the app must not load anything.

Rules are numbered so that tests can name them. "Run" and "read" below mean what they do in [requirements.md](../product/requirements.md).

## Goals

1. A new player gets from the start to a first Apply without knowing what a patch file is.
2. A player who knows the app keeps everything it can do today.
3. Every text in the window is in English or Vietnamese, and changes at once.
4. The app never promises more safety than it has.

## Decisions for the owner

| | Question | Recommended |
|---|---|---|
| 1 | Does the app carry the FunGaming VN name and mark? This is a fork of Gineticus/PoeRedux under the MIT license, which asks to keep its copyright notice | **Agreed on 2026-12-23.** Yes for this fork, with "Based on PoeRedux by Gineticus" and the license in the app. File name, settings folder and backup folder stay `PoeRedux` |
| 2 | May presets include Particles, Effects or Corpses? | Not until they were tested in both games, see PR-6 |
| 3 | Which patches are in Balanced? | **Agreed on 2026-12-23:** the six below |

## Setup

Shown for a game that never had a file. It has two steps: the game, then its file.

- **WZ-1** The setup opens only for a game that never had a file. A saved file that is gone, such as on an unplugged drive, does not open it: the choices stay in view, the status bar says that the file is not there, and the search of `find-game` runs as today.
- **WZ-2** If `GameFinder` finds one install of the game, step 2 shows it as chosen, and one click goes on. If it finds several, none is chosen. If it finds none, the text says to browse.
- **WZ-3** Both games come as `Bundles2\_.index.bin` (Steam, Epic) or `Content.ggpk` (standalone). The launcher decides which, not the game.
- **WZ-4** What is wrong with a file shows in step 2: a wrong name, a missing file, the other game's file.
- **WZ-5** A missing Visual C++ runtime shows before step 1, with its two buttons.
- **WZ-6** The language can be changed in every step.

## Header

From left to right: mark, game file with Change, PoE 1 or PoE 2, Basic or Advanced, EN or VI, the menu "…", window buttons.

- **HD-1** Changing the game stays one click. The setup opens only if that game never had a file.
- **HD-2** The path gives way first: it is cut with an ellipsis, and the tooltip has all of it. A long path never makes the header wider.
- **HD-3** The update button keeps its place beside the path, with its states from `self-update`: hidden, "Update 1.2.5", and off while the app works. A click asks first, and shows what is new (`update-notes`). It can be hidden for one version. "Switch to PoE 2" for a file of the other game is in the status bar.
- **HD-4** The launcher is named only where `GameFinder` found the install. A typed path has no launcher.

### The menu "…"

It has what is needed rarely, so that the status bar has room for what fits the moment.

| English | Vietnamese | Off when |
|---|---|---|
| Check the backup | Kiểm tra bản sao lưu | No backup, the app works, or a search runs |
| Delete the backup… | Xóa bản sao lưu… | The same |
| Profiles… | Bộ lựa chọn… | The app works, a search runs, or the setup is open |
| Copy my choices to PoE 2… | Sao chép lựa chọn sang PoE 2… | The app works or a search runs |
| Undo the copy to PoE 2, after a copy | Hoàn tác việc sao chép sang PoE 2 | The same |
| Copy report | Sao chép báo cáo | The app works |
| Check for a new version | Kiểm tra phiên bản mới | The app works or already looks |
| Logs | Nhật ký | The app works |
| Questions and answers | Hỏi và đáp | Never |
| Remove PoeRedux's files… | Gỡ các tệp của PoeRedux… | The app works or a search runs |

- **MN-1** Check and Delete move here from the status bar, where they are icons without a name today. They take one click more, and Delete is farther from Restore original.
- **MN-2** An item that is off says why, as in `why-off`.
- **MN-3** The menu works with the keyboard: it takes the focus when it opens, and Escape gives it back to "…".
- **MN-4** "Logs" shows what ran, see `recent-logs`.
- **MN-5** The report is in English in both languages, because the person who helps must be able to read it. The window around it follows the language.

## Presets

| Preset | Patches |
|---|---|
| **Balanced** / **Cân bằng** (recommended) | Camera, Minimap, Color Mods, Monster Icons, Shadows, Delirium |
| **Info Only** / **Chỉ thông tin** | Camera, Minimap, Color Mods, Monster Icons |
| **Custom** / **Tùy chỉnh** | What the player chose |

- **PR-1** A preset sets which patches are on, and nothing else. Zoom, colors, icons, kept folders and all other options stay as they are.
- **PR-2** A preset turns off the patches that are not in it. The status bar then says "Balanced turned on. Click Apply to put it into the game." with Undo.
- **PR-3** Custom brings back the last choice that was not a preset. It is off until there is one. Each game has its own.
- **PR-4** Which preset shows as active is worked out from the patches that are on. It is never saved.
- **PR-5** Nothing is turned on without a click. A new player starts with no preset and no patch.
- **PR-6** There is no "Max FPS". Players report dangers that Effects and Particles hide (#71), and Corpses may hide a boss (#74). A preset with them waits until Safe of `effect-presets`, which is built, was seen in both games, for `corpse-boss-revive`, and for a measured gain.
- **PR-7** Presets never turn on an experimental patch.
- **PR-8** A card says what its preset shows and hides, in words made from its patches. No bars and no percentages: see `preset-summary` in [redesign-additions.md](../product/redesign-additions.md).

## Basic mode

Four cards: the zoom with its five presets, the map (Minimap, Monster Icons, Monster Life Bars), Color Mods, and "Clearer screen".

- **MO-1** Both modes show the same choices. Changing the mode changes nothing else.
- **MO-2** If patches are on that Basic has no switch for, a line names them: "Also on in Advanced: Unique Items, Black Screen (Experimental)". With an experimental patch, the line is in the warning color.
- **MO-3** "Clearer screen" has three levels: Show all, Clearer (Shadows and Delirium), and Custom. The level is worked out from the ten patches that hide something. Custom cannot be clicked: it shows that Advanced was used.
- **MO-4** The switch for Monster Icons is called "Monster & object icons". The patch also marks normal and magic monsters and many objects.
- **MO-5** The zoom has a slider from 1.2 to 3.0, the five buttons, its number and a small sketch. The app allows up to 10: a higher zoom set in Advanced shows its number and stays. The rules are at `zoom-preview` in [redesign-additions.md](../product/redesign-additions.md).
- **MO-6** The example lines of Color Mods use the player's own colors. By default Dangerous is red and Good is green.
- **MO-7** The card says: "Hiding skill effects or particles can also hide dangers. Those patches are only in Advanced."
- **MO-8** The line about backups says: "Originals are backed up before patching. Restore original works as long as that backup exists." It is gone when there is no usable backup.
- **MO-9** Settings without a saved mode open in Advanced if the file exists, and in Basic if there is no settings file. An unknown value counts as missing.
- **MO-10** A choice that is not in the game yet says "not applied yet" beside its switch, on "Clearer screen" and in the line of MO-2. A patch that was turned off and has no place in Basic shows only by the gold Apply.

## Advanced mode

The three columns and the panel of today, with all their settings.

- **AD-1** The numbers come from the catalog: PoE 1 has 17 patches and PoE 2 has 18. Kept folders are counted for each game.
- **AD-2** The panel says first what the player sees and may miss, as in `plain-notes`. File names are under Details.
- **AD-3** Corpses, Particles and Effects have the mark "May hide dangers".
- **AD-4** Reset stays, with its Undo.
- **AD-5** A row says "not applied yet" after its summary, as today.
- **AD-6** The choices of Effects and Particles (Clean, Safe, Custom, and hiding only a list), the search for folders, the second color set and the switches for many rows stay in the panel as they are. The prototype does not draw them.

## States

The dot is never the only sign: the text says it too. A = Apply, R = Restore original, D = Delete backup. Apply also needs at least one patch.

| State | Dot | Works | English | Vietnamese |
|---|---|---|---|---|
| Clean | Gray | A | Game files untouched | Tệp game chưa chỉnh sửa |
| Working | White | None | Checking 21,504/65,145 | Đang kiểm tra 21.504/65.145 |
| Downloading an update | White | None | Downloading 1.2.5… | Đang tải 1.2.5… |
| Patched | Green | A, R, D | 1,480 files patched, backed up | Đã vá 1.480 tệp, đã sao lưu |
| After Apply | Green | A, R, D | Applied 6 patches, 1,480 files changed | Đã áp dụng 6 mục, thay đổi 1.480 tệp |
| A patch found nothing | Orange | A, R, D | Applied 5 of 6 patches, 1,204 files changed. Nothing found for Delirium: wrong game or outdated PoE Redux | Đã áp dụng 5 trong 6 mục, thay đổi 1.204 tệp. Không tìm thấy gì cho Sương Delirium: sai game hoặc PoE Redux đã cũ |
| Result too long for the bar | Orange | A, R, D | Applied 5 of 6 patches, 1,204 files changed. 3 things to look at. **[Details]** | Đã áp dụng 5 trong 6 mục, thay đổi 1.204 tệp. Có 3 điều cần xem. **[Chi tiết]** |
| Checking the backup | White | None | Backup 512/1,480 **[Stop]** | Bản sao lưu 512/1.480 **[Dừng]** |
| Backup is good | Green | A, R, D | All 1,480 originals are good | Cả 1.480 tệp gốc đều tốt |
| After Restore | Green | A | Restored 1,480 files | Đã khôi phục 1.480 tệp |
| Replaced by an update | Orange | A, R, D | 1,204 patched files were replaced, probably by a game update. Apply again. **[Apply again]** **[Leave it]** | 1.204 tệp đã vá bị ghi đè, có thể do game cập nhật. Hãy áp dụng lại. **[Áp dụng lại]** **[Bỏ qua]** |
| Replaced by the launcher | Orange | A, R, D | Your launcher put its own files back, or they were verified. **[Apply again]** **[Leave it]** | Launcher đã trả lại tệp của nó, hoặc bạn đã kiểm tra lại tệp game. **[Áp dụng lại]** **[Bỏ qua]** |
| Replaced each time | Orange | A, R, D | Your launcher undoes the patches each time. Applying again will not help until there is a new PoeRedux. **[Apply again]** **[Leave it]** **[Releases]** | Launcher luôn gỡ các mục đã vá. Áp dụng lại sẽ không có tác dụng cho đến khi có PoeRedux mới. **[Áp dụng lại]** **[Bỏ qua]** **[Các phiên bản]** |
| Other game's file | Orange | None | This is a Path of Exile 2 file. Switch to PoE 2, or choose the PoE 1 file. **[Switch to PoE 2]** | Đây là tệp của Path of Exile 2. Hãy chuyển sang PoE 2 hoặc chọn tệp của PoE 1. **[Chuyển sang PoE 2]** |
| Patched elsewhere | Orange | None | This game is patched, but its backup is not in this Windows account. Restore it from the account that patched it, or verify the game files in your launcher. | Game này đã được vá, nhưng bản sao lưu không nằm trong tài khoản Windows này. Hãy khôi phục từ tài khoản đã vá, hoặc kiểm tra lại tệp game trong launcher. |
| Maybe patched | Orange | A, asks first | This game may still be patched. If you are not sure, verify the game files first. | Game này có thể vẫn còn bản vá. Nếu không chắc, hãy kiểm tra lại tệp game trước. |
| Backup deleted | Orange | A | 1,480 files patched, no backup | 1.480 tệp đã vá, không có bản sao lưu |
| Part of the backup missing | Orange | A, R, D | Part of the backup is missing: 12 files cannot be restored. Verify the game files in your launcher. | Thiếu một phần bản sao lưu: không thể khôi phục 12 tệp. Hãy kiểm tra lại tệp game trong launcher. |
| Error, such as a file in use | Red | A, R, D | Another program is using a file that PoeRedux needs. Close the game and retry. **[Copy report]** | Một chương trình khác đang dùng tệp mà PoeRedux cần. Hãy đóng game rồi thử lại. **[Sao chép báo cáo]** |
| Damaged backup | Red | A, R, D | 3 originals in the backup are damaged. Click Restore original, then verify the game files in your launcher. **[Copy report]** | 3 tệp gốc trong bản sao lưu bị hỏng. Hãy bấm Khôi phục gốc, rồi kiểm tra lại tệp game trong launcher. **[Sao chép báo cáo]** |
| Damaged game | Red | A, R, D | The game's files are damaged. Verify the game files in your launcher, then apply again. **[Copy report]** | Tệp game bị hỏng. Hãy kiểm tra lại tệp game trong launcher, rồi áp dụng lại. **[Sao chép báo cáo]** |
| Last run did not finish | Orange | None | The last run did not finish. Repair the game. **[Repair the game]** | Lần chạy trước chưa hoàn tất. Hãy sửa lại game. **[Sửa lại game]** |
| A patch found nothing, new version out | Orange | A, R, D | Delirium found nothing. Version 1.2.6 is out: update **[Update]** | Sương Delirium không tìm thấy gì. Đã có phiên bản 1.2.6: hãy cập nhật **[Cập nhật]** |
| Choices copied | Green | A, R, D | Your choices are copied to PoE 2. The game does not change until you apply them there. **[Undo copy]** | Đã sao chép lựa chọn của bạn sang PoE 2. Game không thay đổi cho đến khi bạn áp dụng ở đó. **[Hoàn tác sao chép]** |
| Runtime missing | Red | D | The Visual C++ runtime that PoeRedux needs is missing. **[Copy report]** **[Get it from Microsoft]** **[Try again]** | Thiếu Visual C++ runtime mà PoeRedux cần để chạy. **[Sao chép báo cáo]** **[Tải từ Microsoft]** **[Thử lại]** |

- **ST-1** The status bar has two lines, and the tooltip has the whole text.
- **ST-2** Order: what runs now, what keeps the app from working, the last result, the backup. This is the order of today.
- **ST-3** Delete backup asks first, and so does Apply when the game may still be patched. The safe answer has the focus. The texts are those of `DeleteBackupWarning` and `MaybePatchedQuestion`.
- **ST-4** While the app works, everything that changes something is off. Language, mode and looking at a patch still work.
- **ST-5** One place left of Restore original has the buttons that fit the state, in brackets in the table. Only one kind shows at a time, in this order: what the state needs (also "Repair the game"), Update after a patch found nothing, Undo of a copy to the other game, Undo of a preset, "Problem in the game?". "Start PoE 2" may stand beside the last one, or alone (`start-game`).
- **ST-6** "Problem in the game?" shows when the game is patched, a patch is on, and nothing else asks for attention.
- **ST-7** Apply is gold when a choice waits or the app does not know what is in the game. Otherwise it is quiet, and still works.
- **ST-8** A result that does not fit into two lines ends in "Details", which opens the whole text.

## Finding the bad patch

The search of `find-bad-patch` keeps its rules. This is where it shows.

- **FD-1** It is one bar above the content, the same in Basic and Advanced. At 1000x540 the content below it scrolls.
- **FD-2** While it runs, all switches, presets and options are off, and so are Apply, Change, Check, Delete, Remove and the update. Restore original stays, and ends the search.
- **FD-3** The result names the patch, also when Basic has no switch for it. "Leave it off" turns it off in both modes.
- **FD-4** `named-file` asks for the text of the game's error in this bar, before the first round.

| English | Vietnamese |
|---|---|
| Problem in the game? | Game bị lỗi? |
| Finding the patch: round 3 | Đang tìm mục gây lỗi: vòng 3 |
| 4 of 7 suspected patches are in the game now. Start the game. Is the problem still there? Close the game before you answer. | Hiện có 4 trong 7 mục nghi ngờ trong game. Hãy mở game. Lỗi còn không? Đóng game trước khi trả lời. |
| Problem is there / Problem is gone / Not sure / Stop | Vẫn còn lỗi / Hết lỗi / Không chắc / Dừng |
| The problem comes with Delirium and is gone without it. | Lỗi xuất hiện khi có Sương Delirium và hết khi không có mục này. |
| Leave it off / Keep it on | Tắt mục này / Vẫn bật |

This table has the main states. The full list for translation is every text in `PoeRedux.Shell`, and every exception of `PoeRedux.Core` that reaches the user.

## Vietnamese

- **VI-1** The words below are fixed. A Vietnamese-speaking player reads all texts before a release.

| English | Vietnamese | Not |
|---|---|---|
| Camera zoom | Độ thu phóng camera | Góc nhìn: that is the angle |
| The game's own zooms and pans are removed | Tắt các chuyển động camera tự động (thu phóng, lia) | xoay: rotation stays |
| Probably by a game update | có thể do game cập nhật | do game cập nhật: it is a guess |
| Microtransactions | Hiệu ứng MTX | Trang phục: outfits stay |
| Monster & object icons | Biểu tượng quái & vật thể | Boss & Quái hiếm: it marks more |
| Restore original | Khôi phục gốc | |
| Not applied yet | chưa áp dụng | chưa lưu: the choice is saved |
| Verify the game files | Kiểm tra lại tệp game | |

- **VI-2** Numbers follow the language: 1,480 and 1.480.
- **VI-3** Lines and items of the game keep the game's language. That is `own-language`.
- **VI-4** The log stays English.

## Style

| Token | Value | Use |
|---|---|---|
| Obsidian 950, 900, 800, 700 | `#06070A`, `#0C0E14`, `#12151F`, `#191D2B` | Window, cards, raised parts, controls |
| Gold 500, 400, 300 | `#EAB308`, `#FACC15`, `#FDE047` | Active parts, links, labels |
| Text, secondary, muted | `#F8FAFC`, `#94A3B8`, `#8390A5` | |
| Success, warning, danger | `#34D399`, `#FB923C`, `#F87171` | Status only |

The mark is the pixel gamepad.

- **SY-1** The warning is orange. The yellow of the first draft (`#FBBF24`) looked the same as the brand gold.
- **SY-2** Text has a contrast of at least 4.5 to 1. The gold button goes from `#FEF08A` to `#CA8A04`, no darker, so that its text can be read over the whole width.
- **SY-3** Cinzel is only for the mark and for English titles: it has no Vietnamese letters. Vietnamese titles use the UI font.
- **SY-4** Plus Jakarta Sans and JetBrains Mono have Vietnamese letters. If they are bundled, their licenses go with them, and the growth of the exe is measured. Otherwise Segoe UI and Consolas stay.

## Size and access

- **SZ-1** Everything can be reached at 1000x540 in both languages: the content scrolls, and the header and status bar stay. This includes the list of found installs.
- **AC-1** Every control works with the keyboard, shows its focus and has a name in the chosen language.
- **AC-2** Results are announced, as in `spoken-status`.

## Building it in Avalonia

- **Language:** one class with a table for each language, without `.resx` or reflection. A test compares the keys and placeholders of both.
- **Finished sentences are the hard part.** `Notice`, `StatusText`, `BackupText`, `ApplyText`, `Summary` and the exceptions of Core are English sentences today. They must become a key with its values, and the view models must raise their changes when the language does. `OnPropertyChanged("")` on one language object does not reach them.
- **Names of patches** come from Core. The window looks them up by `Id`, and falls back to `Name`.
- **Settings:** `language` and `uiMode` are new and optional. Older versions drop them, and nothing else.
- **Release:** check both languages in a trimmed build (`./init.sh --publish`).

## Relation to other features

| Feature | Relation |
|---|---|
| `starter-set` | Balanced takes its place. SS-2 and SS-3 hold: see PR-5 and PR-6 |
| `effect-presets` | Has a choice named "Safe". No other choice uses that word |
| `plain-notes` | AD-2 uses its texts. PN-4 forbids promises about speed |
| `applied-state` | MO-10, AD-5 and ST-7 show it in both modes |
| `find-bad-patch`, `named-file` | FD-1 to FD-4 |
| `backup-check`, `leave-clean`, `player-questions`, `problem-report` | In the menu "…". Copy report also shows after an error and in Details |
| `undone-on-purpose`, `launcher-loop` | "Apply again", "Leave it" and "Releases" are in the place of ST-5 |
| `undo-reset`, `spoken-status`, `small-screens` | Their rules hold here |
| `find-game`, `start-check`, `self-update` | Their parts of the window move, and none goes away |

## Order

1. `two-languages`: English and Vietnamese in the window of today.
2. `quick-presets`, then `basic-mode`, with the menu "…" and the place of ST-5.
3. `first-setup`, then `gold-style`.
4. `max-fps`: a preset that hides more, after the tests in PR-6.

Their rules are in [Part 21](../product/requirements.md#part-21-the-new-design).

**Accepted when**
- *Given* own patches, zoom and colors, *when* a preset and then Custom are clicked, *then* the saved settings are the same as before.
- *Given* Black Screen on in Advanced, *when* Basic opens, *then* it is named there.
- *Given* settings from 1.2.4, *when* the app opens, *then* it is in Advanced with the same choices and no setup.
- *Given* any state in the table, *when* the language changes, *then* no text of the other language is left.
- *Given* 1000x540 in Vietnamese, *then* every control can be reached.
- Three players who do not know the app get to a first Apply on a copy without help.

## Logs and crashes

What the app does when the game crashes, and how a player sees the logs, is in [logs-and-crashes.md](../product/logs-and-crashes.md). The status bar gets no button for it: the logs open from the menu "…".
